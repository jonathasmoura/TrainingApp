using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Authentication;

public static class SecurityDependencyInjection
{
	public static IServiceCollection AddSecurity(this IServiceCollection services, IConfiguration configuration)
	{
		services.AddIdentityCore<ApplicationUser>(options =>
		{
			options.User.RequireUniqueEmail = true;
			options.SignIn.RequireConfirmedEmail = false;
			options.Password.RequiredLength = 12;
			options.Password.RequireDigit = true;
			options.Password.RequireLowercase = true;
			options.Password.RequireUppercase = true;
			options.Password.RequireNonAlphanumeric = true;
			options.Lockout.MaxFailedAccessAttempts = 5;
			options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
		})
		.AddRoles<IdentityRole<Guid>>()
		.AddEntityFrameworkStores<AcademyDbContext>()
		.AddSignInManager()
		.AddDefaultTokenProviders();

		services.Configure<PasswordHasherOptions>(options =>
		{
			options.CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3;
			options.IterationCount = 310_000;
		});
		services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));
		services.AddOptions<AdminSeedOptions>()
			.Bind(configuration.GetSection(AdminSeedOptions.SectionName))
			.Validate(options => !options.IsConfigured ||
				(!string.IsNullOrWhiteSpace(options.UserName) &&
				 !string.IsNullOrWhiteSpace(options.Email) &&
				 !string.IsNullOrWhiteSpace(options.Password) &&
				 !string.IsNullOrWhiteSpace(options.FirstName) &&
				 !string.IsNullOrWhiteSpace(options.LastName)),
				$"{AdminSeedOptions.SectionName} must contain UserName, Email, Password, FirstName and LastName when configured.")
			.ValidateOnStart();
		services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
		services.AddOptions<JwtOptions>()
			.Bind(configuration.GetSection(JwtOptions.SectionName))
			.Validate(options => Encoding.UTF8.GetByteCount(options.Key) >= 32, "Jwt:Key must contain at least 32 bytes.")
			.Validate(options => !string.IsNullOrWhiteSpace(options.Issuer), "Jwt:Issuer is required.")
			.Validate(options => !string.IsNullOrWhiteSpace(options.Audience), "Jwt:Audience is required.")
			.Validate(options => options.ExpirationMinutes is >= 5 and <= 60, "Jwt:ExpirationMinutes must be between 5 and 60.")
			.Validate(options => options.RefreshTokenExpirationDays is >= 1 and <= 90, "Jwt:RefreshTokenExpirationDays must be between 1 and 90.")
			.ValidateOnStart();

		services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
			.AddJwtBearer(options => ConfigureJwtBearer(options, configuration));
		services.AddAuthorization(options =>
		{
			options.AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
				policy.RequireRole(AppRoles.Admin));
			options.AddPolicy(AuthorizationPolicies.AdminOrProfessional, policy =>
				policy.RequireRole(AppRoles.Admin, AppRoles.Professional));
			options.AddPolicy(AuthorizationPolicies.ProfessionalOrMember, policy =>
				policy.RequireRole(AppRoles.Admin, AppRoles.Professional, AppRoles.Member));
			options.AddPolicy(AuthorizationPolicies.AdminOrMember, policy =>
				policy.RequireRole(AppRoles.Admin, AppRoles.Member));
			options.AddPolicy(AuthorizationPolicies.MemberOnly, policy =>
				policy.RequireRole(AppRoles.Member));
			options.AddPolicy(AuthorizationPolicies.AnyRole, policy =>
				policy.RequireRole(AppRoles.Admin, AppRoles.Professional, AppRoles.Member));
			options.AddPolicy(AuthorizationPolicies.AuthenticatedUser, policy =>
				policy.RequireAuthenticatedUser());
		});
		return services;
	}

	private static void ConfigureJwtBearer(JwtBearerOptions options, IConfiguration configuration)
	{
		options.MapInboundClaims = false;
		var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
		options.TokenValidationParameters = new TokenValidationParameters
		{
			ValidateIssuerSigningKey = true,
			IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
			ValidateIssuer = true,
			ValidIssuer = jwtOptions.Issuer,
			ValidateAudience = true,
			ValidAudience = jwtOptions.Audience,
			ValidateLifetime = true,
			NameClaimType = JwtRegisteredClaimNames.Sub,
			RoleClaimType = "role",
			ClockSkew = TimeSpan.Zero
		};
		options.Events = new JwtBearerEvents
		{
			OnChallenge = async context =>
			{
				context.HandleResponse();
				await WriteAuthorizationProblemAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "Autenticação necessária.", "A solicitação exige um token de acesso válido.");
			},
			OnForbidden = async context =>
			{
				await WriteAuthorizationProblemAsync(context.HttpContext, StatusCodes.Status403Forbidden, "Acesso negado.", "Você não tem permissão para acessar este recurso.");
			},
			OnMessageReceived = context =>
			{
				var token = context.Request.Query["access_token"];
				if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs")) context.Token = token;
				return Task.CompletedTask;
			},
			OnTokenValidated = async context =>
			{
				var tokenId = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
				if (string.IsNullOrWhiteSpace(tokenId))
				{
					context.Fail("Missing token identifier (jti).");
					return;
				}
				var blacklist = context.HttpContext.RequestServices.GetRequiredService<ITokenBlacklistService>();
				if (await blacklist.IsRevokedAsync(tokenId, context.HttpContext.RequestAborted)) context.Fail("Token revoked.");
			}
		};
	}

	private static async Task WriteAuthorizationProblemAsync(HttpContext httpContext, int statusCode, string title, string detail)
	{
		if (httpContext.Response.HasStarted) return;

		httpContext.Response.StatusCode = statusCode;
		var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
		await problemDetailsService.WriteAsync(new ProblemDetailsContext
		{
			HttpContext = httpContext,
			ProblemDetails = new ProblemDetails
			{
				Status = statusCode,
				Title = title,
				Detail = detail,
				Instance = httpContext.Request.Path
			}
		});
	}
}
