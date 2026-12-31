using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using System.Reflection;
using System.Threading.RateLimiting;
using TraininApp.API.Extensions;
using TraininApp.API.HealthChecks;
using TraininApp.API.Options;
using TraininApp.API.Realtime;
using TraininApp.API.Swagger;
using TraininApp.Application;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure;
using TraininApp.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddReverseProxyForwardedHeaders();

var corsOptions = builder.Configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
if (corsOptions.AllowedOrigins.Length == 0) throw new InvalidOperationException("Cors:AllowedOrigins deve conter ao menos uma origem explícita.");
builder.Services.AddOptions<CorsOptions>()
	.BindConfiguration(CorsOptions.SectionName)
	.Validate(options => options.AllowedOrigins.Length > 0, "Cors:AllowedOrigins deve conter ao menos uma origem explícita.")
	.ValidateOnStart();
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy => policy
	.WithOrigins(corsOptions.AllowedOrigins)
	.AllowAnyHeader()
	.AllowAnyMethod()
	.AllowCredentials()));
builder.Services.AddOptions<RefreshTokenCookieOptions>()
	.BindConfiguration(RefreshTokenCookieOptions.SectionName)
	.Validate(o => !(o.SameSite == SameSiteMode.None && !o.Secure), "SameSite=None exige Secure=true.")
	.ValidateOnStart();
builder.Services.AddOptions<RateLimitOptions>()
	.BindConfiguration(RateLimitOptions.SectionName)
	.Validate(o => o.LoginPermitLimit > 0 && o.RefreshPermitLimit > 0 && o.RegisterPermitLimit > 0 && o.ForgotPasswordPermitLimit > 0, "Rate limiting permit limits must be positive.")
	.Validate(o => o.WindowSeconds > 0, "Rate limiting window must be positive.")
	.ValidateOnStart();
builder.Services.AddOptions<AuthenticatedRateLimitOptions>()
	.BindConfiguration(AuthenticatedRateLimitOptions.SectionName)
	.Validate(o => o.PermitLimit > 0, "Authenticated rate limiting permit limit must be positive.")
	.Validate(o => o.WindowSeconds > 0, "Authenticated rate limiting window must be positive.")
	.ValidateOnStart();
builder.Services.AddProblemDetails(options =>
{
	options.CustomizeProblemDetails = context =>
	{
		context.ProblemDetails.Instance = context.HttpContext.Request.Path;
	};
});
var rateLimitOptions = builder.Configuration.GetSection(RateLimitOptions.SectionName).Get<RateLimitOptions>() ?? new RateLimitOptions();
var authenticatedRateLimitOptions = builder.Configuration.GetSection(AuthenticatedRateLimitOptions.SectionName).Get<AuthenticatedRateLimitOptions>() ?? new AuthenticatedRateLimitOptions();
builder.Services.AddRateLimiter(options =>
{
options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
options.OnRejected = async (context, cancellationToken) =>
{
	if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
	{
		context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
	}

	var problemDetailsService = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
	await problemDetailsService.WriteAsync(new ProblemDetailsContext
	{
		HttpContext = context.HttpContext,
		ProblemDetails = new ProblemDetails
		{
			Status = StatusCodes.Status429TooManyRequests,
			Title = "Limite de requisições excedido.",
			Detail = "Tente novamente mais tarde.",
			Instance = context.HttpContext.Request.Path
		}
	});
};
	options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
	{
		if (context.User.TryGetUserId(out var userId))
		{
			return RateLimitPartition.GetFixedWindowLimiter(
				$"user:{userId}",
				_ => new FixedWindowRateLimiterOptions
				{
					PermitLimit = authenticatedRateLimitOptions.PermitLimit,
					Window = TimeSpan.FromSeconds(authenticatedRateLimitOptions.WindowSeconds),
					QueueLimit = 0
				});
		}

		return RateLimitPartition.GetNoLimiter("anonymous");
	});

	options.AddPolicy(RateLimitOptions.LoginPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
		context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
		_ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimitOptions.LoginPermitLimit, Window = TimeSpan.FromSeconds(rateLimitOptions.WindowSeconds), QueueLimit = 0 }));
	options.AddPolicy(RateLimitOptions.RefreshPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
		context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
		_ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimitOptions.RefreshPermitLimit, Window = TimeSpan.FromSeconds(rateLimitOptions.WindowSeconds), QueueLimit = 0 }));
	options.AddPolicy(RateLimitOptions.RegisterPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
		context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
		_ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimitOptions.RegisterPermitLimit, Window = TimeSpan.FromSeconds(rateLimitOptions.WindowSeconds), QueueLimit = 0 }));
	options.AddPolicy(RateLimitOptions.ForgotPasswordPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
		context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
		_ => new FixedWindowRateLimiterOptions { PermitLimit = rateLimitOptions.ForgotPasswordPermitLimit, Window = TimeSpan.FromSeconds(rateLimitOptions.WindowSeconds), QueueLimit = 0 }));
});
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
	options.InvalidModelStateResponseFactory = context =>
	{
		var problem = new ValidationProblemDetails(context.ModelState)
		{
			Status = StatusCodes.Status400BadRequest,
			Title = "A requisição contém dados inválidos.",
			Instance = context.HttpContext.Request.Path
		};
		return new BadRequestObjectResult(problem)
		{
			ContentTypes = { "application/problem+json" }
		};
	};
});
builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen(options =>
{
options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml"));
options.DocumentFilter<TagDescriptionsDocumentFilter>();
options.OperationFilter<AuthorizeOperationFilter>();

var definitions = new[]
{
		(Name: "auth", Title: "Autenticação"),
		(Name: "users", Title: "Usuários"),
		(Name: "members", Title: "Membros"),
		(Name: "professionals", Title: "Profissionais"),
		(Name: "plans", Title: "Planos"),
		(Name: "enrollments", Title: "Matrículas"),
		(Name: "exercises", Title: "Exercícios"),
		(Name: "installments", Title: "Parcelas"),
		(Name: "workout-plans", Title: "Fichas de treino"),
		(Name: "timeline", Title: "Timeline"),
		(Name: "academy-units", Title: "Unidades"),
		(Name: "reports", Title: "Relatórios")
	};

foreach (var definition in definitions)
{
	var description = definition.Name switch
	{
		"auth" => "Funcionalidades de cadastro, login, renovação de token e encerramento de sessão dos usuários.",
		"users" => "Funcionalidades de consulta e atualização do perfil e da senha do usuário autenticado.",
		"members" => "Funcionalidades de consulta, atualização e exclusão dos membros cadastrados na academia.",
		"professionals" => "Funcionalidades de consulta, atualização e exclusão dos profissionais da academia.",
		"plans" => "Funcionalidades de criação, consulta, atualização e exclusão dos planos de treinamento.",
		"enrollments" => "Descrição geral: estes endpoints são responsáveis por criar matrículas, alterar o plano contratado e cancelar matrículas de membros da academia.",
		"exercises" => "Funcionalidades de cadastro, consulta, atualização e exclusão dos exercícios de treinamento.",
		"installments" => "Funcionalidades de consulta de parcelas pendentes e registro de pagamentos.",
		"workout-plans" => "Funcionalidades de criação, consulta e atualização das fichas de treino dos membros.",
		"timeline" => "Histórico de atividades relacionadas a membros e profissionais, incluindo matrículas, fichas de treino e pagamentos.",
		"academy-units" => "Funcionalidades de cadastro, consulta, atualização e ativação/desativação das unidades da academia.",
		"reports" => "Relatórios executivos, financeiros e operacionais consolidados por unidade acadêmica.",
		_ => "Funcionalidades da aplicação de gerenciamento da academia.",
	};

	options.SwaggerDoc(definition.Name, new OpenApiInfo
	{
		Title = $"TraininApp API - {definition.Title}",
		Version = "v1",
		Description = description
	});
}
	options.SwaggerDoc("v1", new OpenApiInfo
	{
		Title = "TraininApp API",
		Version = "v1",
		Description = "Documento de compatibilidade para versões anteriores do Swagger UI."
	});

	options.DocInclusionPredicate((documentName, apiDescription) =>
		documentName == "v1" || apiDescription.GroupName == documentName);

	options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
	{
		Name = "Authorization",
		Type = SecuritySchemeType.Http,
		Scheme = "bearer",
		BearerFormat = "JWT",
		In = ParameterLocation.Header,
		Description = "Enter a valid JWT token using the Bearer scheme."
	});
});

builder.Services.AddSignalR();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IPaymentNotifier, SignalRPaymentNotifier>();
builder.Services.AddHostedService<PaymentOutboxProcessor>();
builder.Services.AddHostedService<InstallmentDelinquencyProcessor>();
builder.Services.AddHostedService<EnrollmentExpirationProcessor>();
builder.Services.AddOptions<OutboxHealthOptions>()
	.BindConfiguration(OutboxHealthOptions.SectionName)
	.Validate(o => o.MaxStalePendingCount >= 0, "MaxStalePendingCount must be non-negative.")
	.Validate(o => o.MaxPendingAgeMinutes > 0, "MaxPendingAgeMinutes must be positive.")
	.Validate(o => o.MaxDeadLetterWarningCount >= 0, "MaxDeadLetterWarningCount must be non-negative.")
	.Validate(o => o.ProbeTimeoutSeconds > 0, "ProbeTimeoutSeconds must be positive.")
	.ValidateOnStart();
builder.Services.AddHealthChecks()
	.AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy("Process is alive."), tags: ["live"])
	.AddCheck<DatabaseHealthCheck>("database", tags: ["ready"])
	.AddCheck<PaymentOutboxHealthCheck>("payment_outbox", tags: ["ready"]);
var app = builder.Build();

app.UseForwardedHeaders();

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
	var exception = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
	if (exception is ValidationException validationException)
	{
		context.Response.StatusCode = StatusCodes.Status400BadRequest;
		context.Response.ContentType = "application/problem+json";
		var errors = validationException.Errors.GroupBy(x => x.PropertyName).ToDictionary(x => x.Key, x => x.Select(error => error.ErrorMessage).ToArray());
		await context.Response.WriteAsJsonAsync(new ValidationProblemDetails(errors)
		{
			Status = StatusCodes.Status400BadRequest,
			Title = "A requisição contém dados inválidos.",
			Instance = context.Request.Path
		});
		return;
	}

	if (exception is TraininApp.Application.Exceptions.ConcurrencyConflictException)
	{
		context.Response.StatusCode = StatusCodes.Status409Conflict;
		context.Response.ContentType = "application/problem+json";
		await context.Response.WriteAsJsonAsync(new ProblemDetails
		{
			Status = StatusCodes.Status409Conflict,
			Title = "concurrency_conflict",
			Detail = "O registro foi atualizado por outra operação. Recarregue os dados e tente novamente.",
			Instance = context.Request.Path
		}, options: null, contentType: "application/problem+json");
		return;
	}

	if (exception is TraininApp.Application.Exceptions.UniqueConstraintViolationException)
	{
		context.Response.StatusCode = StatusCodes.Status409Conflict;
		context.Response.ContentType = "application/problem+json";
		await context.Response.WriteAsJsonAsync(new ProblemDetails
		{
			Status = StatusCodes.Status409Conflict,
			Title = "unique_constraint_conflict",
			Detail = "Já existe um registro ativo conflitante com os dados informados.",
			Instance = context.Request.Path
		}, options: null, contentType: "application/problem+json");
		return;
	}

	context.Response.StatusCode = StatusCodes.Status500InternalServerError;
	await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = "Ocorreu um erro interno." });
}));

app.UseStatusCodePages();

await using (var scope = app.Services.CreateAsyncScope())
{
	await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(app.Lifetime.ApplicationStopping);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
	app.MapOpenApi();
	app.UseSwagger();
	app.UseSwaggerUI(options =>
	{
		options.SwaggerEndpoint("/swagger/auth/swagger.json", "Autenticação");
		options.SwaggerEndpoint("/swagger/users/swagger.json", "Usuários");
		options.SwaggerEndpoint("/swagger/members/swagger.json", "Membros");
		options.SwaggerEndpoint("/swagger/professionals/swagger.json", "Profissionais");
		options.SwaggerEndpoint("/swagger/plans/swagger.json", "Planos");
		options.SwaggerEndpoint("/swagger/enrollments/swagger.json", "Matrículas");
		options.SwaggerEndpoint("/swagger/exercises/swagger.json", "Exercícios");
		options.SwaggerEndpoint("/swagger/installments/swagger.json", "Parcelas");
		options.SwaggerEndpoint("/swagger/workout-plans/swagger.json", "Fichas de treino");
		options.SwaggerEndpoint("/swagger/timeline/swagger.json", "Timeline");
		options.SwaggerEndpoint("/swagger/academy-units/swagger.json", "Unidades");
		options.SwaggerEndpoint("/swagger/reports/swagger.json", "Relatórios");
	});
}

app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapHub<PaymentsHub>("/hubs/payments").RequireAuthorization();
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
	Predicate = check => check.Tags.Contains("live"),
	ResponseWriter = SanitizedHealthCheckResponseWriter.WriteAsync
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
	Predicate = check => check.Tags.Contains("ready"),
	ResponseWriter = SanitizedHealthCheckResponseWriter.WriteAsync
}).AllowAnonymous();

app.Run();

public partial class Program { }
