using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence;

public sealed class AcademyDbContext(DbContextOptions<AcademyDbContext> options) : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IReadOnlyAcademyContext, IUnitOfWork
{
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
	IQueryable<Member> IReadOnlyAcademyContext.Members => Members;
	IQueryable<Professional> IReadOnlyAcademyContext.Professionals => Professionals;
	IQueryable<Exercise> IReadOnlyAcademyContext.Exercises => Exercises;
	IQueryable<Plan> IReadOnlyAcademyContext.Plans => Plans;
	protected override void OnModelCreating(ModelBuilder b)
	{
		base.OnModelCreating(b);
		foreach (var entity in b.Model.GetEntityTypes().Where(e => e.ClrType.IsSubclassOf(typeof(TraininApp.Domain.Common.BaseEntity))))
		{ b.Entity(entity.ClrType).Property("Id").ValueGeneratedNever(); b.Entity(entity.ClrType).Property("CreatedAt").IsRequired(); b.Entity(entity.ClrType).Property("Active").HasDefaultValue(true); }
		foreach (var property in b.Model.GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => p.ClrType == typeof(decimal))) property.SetColumnType("decimal(18,2)");
		b.Entity<Member>().HasIndex(x => x.TaxId).IsUnique(); b.Entity<Professional>().HasIndex(x => x.TaxId).IsUnique(); b.Entity<Professional>().HasIndex(x => x.LicenseNumber).IsUnique();
		b.Entity<Member>().HasIndex(x => x.UserId).IsUnique();
		b.Entity<Member>().Property(x => x.Name).HasMaxLength(150).IsRequired();
		b.Entity<Member>().Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		b.Entity<Member>().Property(x => x.GuardianName).HasMaxLength(150);
		b.Entity<Member>().Property(x => x.GuardianTaxId).HasMaxLength(14);
		b.Entity<Professional>().Property(x => x.Name).HasMaxLength(150).IsRequired();
		b.Entity<Professional>().Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		b.Entity<Professional>().Property(x => x.LicenseNumber).HasMaxLength(30).IsRequired();
		b.Entity<Professional>().Property(x => x.Specialty).HasMaxLength(100).IsRequired();
		b.Entity<Professional>().HasIndex(x => x.UserId).IsUnique();
		b.Entity<Plan>().Property(x => x.Name).HasMaxLength(100).IsRequired();
		b.Entity<Plan>().HasIndex(x => x.Name).IsUnique();
		b.Entity<Exercise>().Property(x => x.Name).HasMaxLength(100).IsRequired();
		b.Entity<Exercise>().HasIndex(x => x.Name).IsUnique();
		b.Entity<Exercise>().Property(x => x.Equipment).HasMaxLength(100).IsRequired();
		b.Entity<Exercise>().Property(x => x.VideoUrl).HasMaxLength(500);
		b.Entity<Member>().HasOne<ApplicationUser>().WithOne().HasForeignKey<Member>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
		b.Entity<Professional>().HasOne<ApplicationUser>().WithOne().HasForeignKey<Professional>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
		b.Entity<Enrollment>().Property(x => x.RowVersion).IsRowVersion(); b.Entity<Installment>().Property(x => x.RowVersion).IsRowVersion();
		b.Entity<Enrollment>().HasMany(x => x.Installments).WithOne(x => x.Enrollment).HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Cascade);
		b.Entity<WorkoutPlan>().HasMany(x => x.Items).WithOne().HasForeignKey(x => x.WorkoutPlanId).OnDelete(DeleteBehavior.Cascade);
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
		b.Entity<IdempotencyRecord>().Property(x => x.CreatedAtUtc).IsRequired();
		b.Entity<PaymentOutboxMessage>().Property(x => x.CreatedAtUtc).IsRequired();
		b.Entity<PaymentOutboxMessage>().Property(x => x.LastError).HasMaxLength(256);
		b.Entity<PaymentOutboxMessage>().Property(x => x.RowVersion).IsRowVersion();
		b.Entity<PaymentOutboxMessage>().HasIndex(x => new { x.ProcessedAtUtc, x.NextAttemptAtUtc, x.ClaimedAtUtc, x.CreatedAtUtc });
		b.Entity<RefreshToken>().Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
		b.Entity<RefreshToken>().Property(x => x.CreatedAtUtc).IsRequired();
		b.Entity<RefreshToken>().Property(x => x.ExpiresAtUtc).IsRequired();
		b.Entity<RefreshToken>().Property(x => x.RevokedReason).HasMaxLength(50).IsRequired(false);
		b.Entity<RefreshToken>().Property(x => x.RowVersion).IsRowVersion();
		b.Entity<RefreshToken>().HasIndex(x => x.TokenHash).IsUnique();
		b.Entity<RefreshToken>().HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
		b.Entity<RefreshToken>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
	}
}

