using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Interfaces;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.CQRS;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;

namespace TraininApp.Infrastructure;

public static class DependencyInjection
{
	public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
	{
		var connectionString = configuration.GetConnectionString("DefaultConnection");
		if (string.IsNullOrWhiteSpace(connectionString))
			throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be configured through User Secrets or an environment secret.");

		services.AddDbContext<AcademyDbContext>(options => options.UseSqlServer(connectionString));
		services.AddSecurity(configuration);
		services.AddDistributedMemoryCache();
		services.AddScoped<IUnitOfWork, UnitOfWork>();
		services.AddScoped<DatabaseSeeder>();
		services.AddScoped<IReadOnlyAcademyContext>(sp => sp.GetRequiredService<AcademyDbContext>());
		services.AddScoped<IMemberRepository, MemberRepository>();
		services.AddScoped<IProfessionalRepository, ProfessionalRepository>();
		services.AddScoped<IExerciseRepository, ExerciseRepository>();
		services.AddScoped<IPlanRepository, PlanRepository>();
		services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
		services.AddScoped<IInstallmentRepository, InstallmentRepository>();
		services.AddScoped<IWorkoutPlanRepository, WorkoutPlanRepository>();
		services.AddSingleton<ITokenBlacklistService, TokenBlacklistService>();
		services.AddScoped<IIdempotencyService, IdempotencyService>();
		services.AddScoped<IPaymentOutboxWriter, PaymentOutboxWriter>();
		services.AddScoped<ITokenService, JwtTokenService>();
		services.AddScoped<IResourceOwnershipService, ResourceOwnershipService>();
		services.AddScoped<IPasswordResetEmailSender, PasswordResetEmailSender>();
		services.AddScoped<IDispatcher, Dispatcher>();
		services.AddScoped<ITimelineService, TimelineService>();
		services.AddScoped<ISoftDeleteCascadeService, SoftDeleteCascadeService>();
		services.AddScoped<IAcademyUnitRepository, AcademyUnitRepository>();
		services.AddSingleton(TimeProvider.System);
		services.AddScoped<IInstallmentReadRepository, InstallmentReadRepository>();
		services.AddScoped<IUnitCheckInRepository, UnitCheckInRepository>();
		services.AddScoped<IUnitCheckInReadRepository, UnitCheckInReadRepository>();
		services.AddScoped<IPaymentOutboxDeadLetterStore, PaymentOutboxDeadLetterStore>();
		services.AddScoped<IOutboxAuditService, OutboxAuditService>();
		services.AddScoped<IDelinquencyAuditService, DelinquencyAuditService>();
		services.AddScoped<IUnitReportReadRepository, UnitReportReadRepository>();
		services.AddScoped<IAcademyUnitConcurrencyService, AcademyUnitConcurrencyService>();
		services.AddScoped<IIdentityService, IdentityService>();

		return services;
	}
}
