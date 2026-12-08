using Microsoft.OpenApi;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using TraininApp.API.Realtime;
using TraininApp.API.Options;
using TraininApp.API.Swagger;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure;
using TraininApp.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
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
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Instance = context.HttpContext.Request.Path;
    };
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
        (Name: "timeline", Title: "Timeline")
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
            _ => "Funcionalidades da aplicação de gerenciamento da academia."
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
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IPaymentNotifier, SignalRPaymentNotifier>();
builder.Services.AddHostedService<PaymentOutboxProcessor>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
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
    });
}

app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<PaymentsHub>("/hubs/payments");

app.Run();

