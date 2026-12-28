using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Infrastructure.Persistence;

public sealed class AcademyDbContext(
	DbContextOptions<AcademyDbContext> options)
	: IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options),
	  IReadOnlyAcademyContext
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

		b.Entity<AcademyUnit>().Property(x => x.Code).HasMaxLength(20).IsRequired();
		b.Entity<AcademyUnit>().Property(x => x.Name).HasMaxLength(150).IsRequired();
		b.Entity<AcademyUnit>().Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		b.Entity<AcademyUnit>().Property(x => x.TimeZoneId).HasMaxLength(64).IsRequired();
		b.Entity<AcademyUnit>().HasIndex(x => x.Code).IsUnique().HasFilter("[Active] = 1");
		b.Entity<AcademyUnit>().HasIndex(x => x.TaxId).IsUnique().HasFilter("[Active] = 1");

		b.Entity<Member>().HasIndex(x => x.TaxId).IsUnique().HasFilter("[Active] = 1");
		b.Entity<Member>().HasIndex(x => x.UserId).IsUnique().HasFilter("[Active] = 1");
		b.Entity<Member>().HasIndex(x => x.HomeUnitId);
		b.Entity<Member>().Property(x => x.HomeUnitId).HasDefaultValue(AcademyUnit.DefaultHeadquartersId);
		b.Entity<Member>().Property(x => x.Name).HasMaxLength(150).IsRequired();
		b.Entity<Member>().Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		b.Entity<Member>().Property(x => x.GuardianName).HasMaxLength(150);
		b.Entity<Member>().Property(x => x.GuardianTaxId).HasMaxLength(14);
		b.Entity<Member>().Property(x => x.ParQSignedAtUtc);
		b.Entity<Member>().HasOne<AcademyUnit>().WithMany().HasForeignKey(x => x.HomeUnitId).OnDelete(DeleteBehavior.Restrict);
		b.Entity<Member>().HasOne<ApplicationUser>().WithOne().HasForeignKey<Member>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);

		b.Entity<Professional>().HasIndex(x => x.TaxId).IsUnique().HasFilter("[Active] = 1");
		b.Entity<Professional>().HasIndex(x => x.LicenseNumber).IsUnique().HasFilter("[Active] = 1");
		b.Entity<Professional>().HasIndex(x => x.UserId).IsUnique().HasFilter("[Active] = 1");
		b.Entity<Professional>().Property(x => x.Name).HasMaxLength(150).IsRequired();
		b.Entity<Professional>().Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		b.Entity<Professional>().Property(x => x.LicenseNumber).HasMaxLength(30).IsRequired();
		b.Entity<Professional>().Property(x => x.Specialty).HasMaxLength(100).IsRequired();

		b.Entity<Plan>().Property(x => x.Name).HasMaxLength(100).IsRequired();
		b.Entity<Plan>().Property(x => x.CancellationFeePercentage).HasPrecision(5, 2);
		b.Entity<Plan>().Property(x => x.AccessScope).HasDefaultValue(EPlanAccessScope.SingleUnit).HasSentinel((EPlanAccessScope)0);
		b.Entity<Plan>().HasIndex(x => x.Name).IsUnique().HasFilter("[Active] = 1");

		b.Entity<Exercise>().Property(x => x.Name).HasMaxLength(100).IsRequired();
		b.Entity<Exercise>().HasIndex(x => x.Name).IsUnique().HasFilter("[Active] = 1");
		b.Entity<Exercise>().Property(x => x.Equipment).HasMaxLength(100).IsRequired();
		b.Entity<Exercise>().Property(x => x.VideoUrl).HasMaxLength(500);

		b.Entity<Member>().HasOne<ApplicationUser>().WithOne().HasForeignKey<Member>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
		b.Entity<Professional>().HasOne<ApplicationUser>().WithOne().HasForeignKey<Professional>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);

		b.Entity<Enrollment>(e =>
		{
			e.Property(x => x.RowVersion).IsRowVersion();
			e.Property(x => x.HomeUnitId).HasDefaultValue(AcademyUnit.DefaultHeadquartersId);
			e.HasOne<AcademyUnit>().WithMany().HasForeignKey(x => x.HomeUnitId).OnDelete(DeleteBehavior.Restrict);
			e.HasMany(x => x.Installments).WithOne(x => x.Enrollment).HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
			e.HasIndex(x => x.MemberId).IsUnique().HasFilter("[Status] IN (0, 3) AND [Active] = 1");
			e.HasIndex(x => new { x.HomeUnitId, x.Status, x.StartDate });
			e.Property(x => x.FrozenAt);
		});

		b.Entity<Installment>(i =>
		{
			i.Property(x => x.RowVersion).IsRowVersion();
			i.Property(x => x.UnitId).HasDefaultValue(AcademyUnit.DefaultHeadquartersId);
			i.HasOne<AcademyUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
			i.HasIndex(x => new { x.UnitId, x.Status, x.DueDate });
			i.Property(x => x.IsCancellationFee).HasDefaultValue(false);
		});

		b.Entity<WorkoutPlan>(wp =>
		{
			wp.Property(x => x.Goal).HasMaxLength(200).IsRequired();
			wp.Property(x => x.Notes).HasMaxLength(1000);
			wp.Property(x => x.Version).IsRequired();
			wp.Property(x => x.Status).IsRequired();
			wp.Property(x => x.ClosedAt);
			wp.Property(x => x.RowVersion).IsRowVersion();
			wp.HasIndex(x => x.MemberId)
				.HasDatabaseName(DbUniqueConstraintNames.WorkoutPlansMemberIdActive)
				.IsUnique()
				.HasFilter("[Status] = 0 AND [Active] = 1");
			wp.HasIndex(x => new { x.MemberId, x.Version })
				.HasDatabaseName(DbUniqueConstraintNames.WorkoutPlansMemberIdVersion)
				.IsUnique()
				.HasFilter("[Active] = 1");
			wp.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
			wp.HasOne<Professional>().WithMany().HasForeignKey(x => x.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
			wp.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.WorkoutPlanId).OnDelete(DeleteBehavior.Restrict);
		});

		b.Entity<WorkoutItem>(wi =>
		{
			wi.Property(x => x.Split).HasMaxLength(30).IsRequired();
			wi.Property(x => x.Order).IsRequired();
			wi.Property(x => x.Sets).IsRequired();
			wi.Property(x => x.Repetitions).IsRequired();
			wi.Property(x => x.Weight).HasPrecision(10, 2);
			wi.Property(x => x.RestSeconds).IsRequired();
			wi.Property(x => x.Notes).HasMaxLength(300);
			wi.HasIndex(x => new { x.WorkoutPlanId, x.Split, x.Order });
			wi.HasOne(x => x.Exercise).WithMany().HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Restrict);
		});
		b.Entity<UnitCheckIn>(ci =>
		{
			ci.ToTable("UnitCheckIns");
			ci.HasKey(x => x.Id);
			ci.Property(x => x.UnitId).IsRequired();
			ci.Property(x => x.MemberId).IsRequired();
			ci.Property(x => x.EnrollmentId).IsRequired();
			ci.Property(x => x.LocalDate).IsRequired();
			ci.Property(x => x.CheckedInAtUtc).IsRequired();
			ci.HasIndex(x => new { x.UnitId, x.MemberId, x.LocalDate })
				.HasDatabaseName(DbUniqueConstraintNames.UnitCheckInsUnitIdMemberIdLocalDate)
				.IsUnique();
			ci.HasIndex(x => new { x.UnitId, x.CheckedInAtUtc, x.Id });
			ci.HasIndex(x => new { x.MemberId, x.CheckedInAtUtc });
			ci.HasOne<AcademyUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
			ci.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
			ci.HasOne<Enrollment>().WithMany().HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
		});

		b.Entity<TimelineEntry>().ToTable("TimelineEntries");
		b.Entity<TimelineEntry>().HasKey(x => x.Id);
		b.Entity<TimelineEntry>().Property(x => x.EventType).IsRequired().HasMaxLength(100);
		b.Entity<TimelineEntry>().Property(x => x.Title).IsRequired().HasMaxLength(200);
		b.Entity<TimelineEntry>().Property(x => x.Description).IsRequired().HasMaxLength(1000);
		b.Entity<TimelineEntry>().Property(x => x.OccurredAtUtc).IsRequired();
		b.Entity<TimelineEntry>().HasIndex(x => new { x.MemberId, x.OccurredAtUtc });
		b.Entity<TimelineEntry>().HasIndex(x => new { x.ProfessionalId, x.OccurredAtUtc });

		b.Entity<IdempotencyRecord>().HasIndex(x => x.Key).IsUnique();
		b.Entity<IdempotencyRecord>().Property(x => x.Key).HasMaxLength(128).IsRequired();
		b.Entity<IdempotencyRecord>().Property(x => x.RequestFingerprint).HasMaxLength(64).IsRequired();
		b.Entity<IdempotencyRecord>().Property(x => x.ResponsePayloadJson);
		b.Entity<IdempotencyRecord>().Property(x => x.StatusCode).HasDefaultValue(200);
		b.Entity<IdempotencyRecord>().Property(x => x.CreatedAtUtc).IsRequired();

		b.Entity<PaymentOutboxMessage>().Property(x => x.CreatedAtUtc).IsRequired();
		b.Entity<PaymentOutboxMessage>().Property(x => x.LastError).HasMaxLength(256);
		b.Entity<PaymentOutboxMessage>().Property(x => x.RowVersion).IsRowVersion();
		b.Entity<PaymentOutboxMessage>().HasIndex(x => new { x.ProcessedAtUtc, x.DeadLetteredAtUtc, x.NextAttemptAtUtc, x.ClaimedAtUtc, x.CreatedAtUtc });

		b.Entity<RefreshToken>().Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
		b.Entity<RefreshToken>().Property(x => x.CreatedAtUtc).IsRequired();
		b.Entity<RefreshToken>().Property(x => x.ExpiresAtUtc).IsRequired();
		b.Entity<RefreshToken>().Property(x => x.RevokedReason).HasMaxLength(50).IsRequired(false);
		b.Entity<RefreshToken>().Property(x => x.RowVersion).IsRowVersion();
		b.Entity<RefreshToken>().HasIndex(x => x.TokenHash).IsUnique();
		b.Entity<RefreshToken>().HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
		b.Entity<RefreshToken>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
	}

	public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		=> DbExceptionTranslator.ExecuteSaveChangesAsync(() => base.SaveChangesAsync(cancellationToken));
}