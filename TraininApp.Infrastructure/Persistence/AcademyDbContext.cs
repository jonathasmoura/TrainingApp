using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence;

public sealed class AcademyDbContext(DbContextOptions<AcademyDbContext> options) : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IReadOnlyAcademyContext
{
	public DbSet<AcademyUnit> AcademyUnits => Set<AcademyUnit>();
	public DbSet<Member> Members => Set<Member>();
	public DbSet<Professional> Professionals => Set<Professional>();
	public DbSet<Exercise> Exercises => Set<Exercise>();
	public DbSet<Plan> Plans => Set<Plan>();
	public DbSet<Enrollment> Enrollments => Set<Enrollment>();
	public DbSet<Installment> Installments => Set<Installment>();
	public DbSet<WorkoutPlan> WorkoutPlans => Set<WorkoutPlan>();
	public DbSet<WorkoutItem> WorkoutItems => Set<WorkoutItem>();
	public DbSet<TimelineEntry> TimelineEntries => Set<TimelineEntry>();
	public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
	public DbSet<PaymentOutboxMessage> PaymentOutboxMessages => Set<PaymentOutboxMessage>();
	public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
	public DbSet<UnitCheckIn> UnitCheckIns => Set<UnitCheckIn>();

	IQueryable<AcademyUnit> IReadOnlyAcademyContext.AcademyUnits => AcademyUnits;
	IQueryable<Member> IReadOnlyAcademyContext.Members => Members;
	IQueryable<Professional> IReadOnlyAcademyContext.Professionals => Professionals;
	IQueryable<Exercise> IReadOnlyAcademyContext.Exercises => Exercises;
	IQueryable<Plan> IReadOnlyAcademyContext.Plans => Plans;
	IQueryable<Enrollment> IReadOnlyAcademyContext.Enrollments => Enrollments;
	IQueryable<Installment> IReadOnlyAcademyContext.Installments => Installments;
	IQueryable<WorkoutPlan> IReadOnlyAcademyContext.WorkoutPlans => WorkoutPlans;
	IQueryable<WorkoutItem> IReadOnlyAcademyContext.WorkoutItems => WorkoutItems;
	IQueryable<UnitCheckIn> IReadOnlyAcademyContext.UnitCheckIns => UnitCheckIns;

	protected override void OnModelCreating(ModelBuilder b)
	{
		base.OnModelCreating(b);

		foreach (var entity in b.Model.GetEntityTypes().Where(e => e.ClrType.IsSubclassOf(typeof(BaseEntity))))
		{
			b.Entity(entity.ClrType).Property("Id").ValueGeneratedNever();
			b.Entity(entity.ClrType).Property("CreatedAt").IsRequired();
			b.Entity(entity.ClrType).Property("Active").HasDefaultValue(true);

			var parameter = Expression.Parameter(entity.ClrType, "e");
			var activeProperty = Expression.Property(parameter, nameof(BaseEntity.Active));
			var filter = Expression.Lambda(activeProperty, parameter);
			b.Entity(entity.ClrType).HasQueryFilter(filter);
		}

		foreach (var property in b.Model.GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => p.ClrType == typeof(decimal)))
			property.SetColumnType("decimal(18,2)");

		b.ApplyConfigurationsFromAssembly(typeof(AcademyDbContext).Assembly);
	}

	public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		=> DbExceptionTranslator.ExecuteSaveChangesAsync(() => base.SaveChangesAsync(cancellationToken));
}
