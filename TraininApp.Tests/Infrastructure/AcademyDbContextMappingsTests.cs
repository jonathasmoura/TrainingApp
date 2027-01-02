
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Infrastructure;

public sealed class AcademyDbContextMappingsTests
{
	private static AcademyDbContext CreateSqlServerContext()
	{
		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=TraininApp_ModelAudit;Trusted_Connection=True;")
			.Options;

		return new AcademyDbContext(options);
	}

	[Fact]
	public void InfrastructureAssembly_ShouldExposeAllFourteenEntityTypeConfigurations_InMappingsNamespace()
	{
		var infrastructureAssembly = typeof(AcademyDbContext).Assembly;

		var expectedEntities = new HashSet<Type>
		{
			typeof(AcademyUnit),
			typeof(Member),
			typeof(Professional),
			typeof(Plan),
			typeof(Exercise),
			typeof(Enrollment),
			typeof(Installment),
			typeof(WorkoutPlan),
			typeof(WorkoutItem),
			typeof(UnitCheckIn),
			typeof(TimelineEntry),
			typeof(IdempotencyRecord),
			typeof(PaymentOutboxMessage),
			typeof(RefreshToken)
		};

		var configurationTypes = infrastructureAssembly.GetTypes()
			.Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true }
						&& t.Namespace == "TraininApp.Infrastructure.Persistence.Mappings")
			.SelectMany(t => t.GetInterfaces()
				.Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>))
				.Select(i => new { ConfigurationType = t, EntityType = i.GetGenericArguments()[0] }))
			.ToList();

		Assert.Equal(14, configurationTypes.Count);
		Assert.Equal(expectedEntities, configurationTypes.Select(x => x.EntityType).ToHashSet());
	}

	[Fact]
	public void OnModelCreating_ShouldPreserveAllBaseEntityConventionsAndDecimalPrecisions()
	{
		using var context = CreateSqlServerContext();
		var model = context.Model;

		foreach (var entityType in model.GetEntityTypes().Where(e => e.ClrType.IsSubclassOf(typeof(BaseEntity))))
		{
			var idProp = entityType.FindProperty(nameof(BaseEntity.Id))!;
			Assert.Equal(ValueGenerated.Never, idProp.ValueGenerated);

			var createdAtProp = entityType.FindProperty(nameof(BaseEntity.CreatedAt))!;
			Assert.False(createdAtProp.IsNullable);

			var activeProp = entityType.FindProperty(nameof(BaseEntity.Active))!;
			Assert.Equal(true, activeProp.GetDefaultValue());

			Assert.NotEmpty(entityType.GetDeclaredQueryFilters());
		}

		var planFee = model.FindEntityType(typeof(Plan))!.FindProperty(nameof(Plan.CancellationFeePercentage))!;
		Assert.Equal(5, planFee.GetPrecision());
		Assert.Equal(2, planFee.GetScale());

		var workoutWeight = model.FindEntityType(typeof(WorkoutItem))!.FindProperty(nameof(WorkoutItem.Weight))!;
		Assert.Equal(10, workoutWeight.GetPrecision());
		Assert.Equal(2, workoutWeight.GetScale());

		var defaultDecimalProperties = model.GetEntityTypes()
			.SelectMany(e => e.GetProperties())
			.Where(p => p.ClrType == typeof(decimal)
						&& p != planFee
						&& p != workoutWeight)
			.ToList();

		Assert.NotEmpty(defaultDecimalProperties);
		Assert.All(defaultDecimalProperties, p => Assert.Equal("decimal(18,2)", p.GetColumnType()));
	}

	[Fact]
	public void OnModelCreating_ShouldPreserveAllIndexesConstraintsRowVersionsAndForeignKeys()
	{
		using var context = CreateSqlServerContext();
		var model = context.Model;

		// AcademyUnit
		var unit = model.FindEntityType(typeof(AcademyUnit))!;
		Assert.Equal(20, unit.FindProperty(nameof(AcademyUnit.Code))!.GetMaxLength());
		Assert.Equal(150, unit.FindProperty(nameof(AcademyUnit.Name))!.GetMaxLength());
		Assert.Equal(14, unit.FindProperty(nameof(AcademyUnit.TaxId))!.GetMaxLength());
		Assert.Equal(64, unit.FindProperty(nameof(AcademyUnit.TimeZoneId))!.GetMaxLength());
		Assert.Contains(unit.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(AcademyUnit.Code)]));
		Assert.Contains(unit.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(AcademyUnit.TaxId)]));

		// Member (incluindo verificação de que não há FK duplicada para ApplicationUser)
		var member = model.FindEntityType(typeof(Member))!;
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, member.FindProperty(nameof(Member.HomeUnitId))!.GetDefaultValue());
		Assert.Contains(member.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Member.TaxId)]));
		Assert.Contains(member.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Member.UserId)]));
		Assert.Single(member.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(ApplicationUser) && fk.DeleteBehavior == DeleteBehavior.Restrict);
		Assert.Single(member.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(AcademyUnit) && fk.DeleteBehavior == DeleteBehavior.Restrict);

		// Professional
		var professional = model.FindEntityType(typeof(Professional))!;
		Assert.Equal(30, professional.FindProperty(nameof(Professional.LicenseNumber))!.GetMaxLength());
		Assert.Equal(100, professional.FindProperty(nameof(Professional.Specialty))!.GetMaxLength());
		Assert.Contains(professional.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Professional.LicenseNumber)]));
		Assert.Single(professional.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(ApplicationUser) && fk.DeleteBehavior == DeleteBehavior.Restrict);

		// Plan & Exercise
		var plan = model.FindEntityType(typeof(Plan))!;
		Assert.Equal(EPlanAccessScope.SingleUnit, plan.FindProperty(nameof(Plan.AccessScope))!.GetDefaultValue());
		Assert.Contains(plan.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Plan.Name)]));

		var exercise = model.FindEntityType(typeof(Exercise))!;
		Assert.Equal(500, exercise.FindProperty(nameof(Exercise.VideoUrl))!.GetMaxLength());
		Assert.Contains(exercise.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Exercise.Name)]));

		// Enrollment & Installment
		var enrollment = model.FindEntityType(typeof(Enrollment))!;
		Assert.True(enrollment.FindProperty(nameof(Enrollment.RowVersion))!.IsConcurrencyToken);
		Assert.Contains(enrollment.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[Status] IN (0, 3) AND [Active] = 1" && i.Properties.Select(p => p.Name).SequenceEqual([nameof(Enrollment.MemberId)]));

		var installment = model.FindEntityType(typeof(Installment))!;
		Assert.True(installment.FindProperty(nameof(Installment.RowVersion))!.IsConcurrencyToken);
		Assert.Equal(false, installment.FindProperty(nameof(Installment.IsCancellationFee))!.GetDefaultValue());

		// WorkoutPlan & WorkoutItem
		var workoutPlan = model.FindEntityType(typeof(WorkoutPlan))!;
		Assert.True(workoutPlan.FindProperty(nameof(WorkoutPlan.RowVersion))!.IsConcurrencyToken);
		Assert.Contains(workoutPlan.GetIndexes(), i => i.GetDatabaseName() == DbUniqueConstraintNames.WorkoutPlansMemberIdActive && i.IsUnique && i.GetFilter() == "[Status] = 0 AND [Active] = 1");
		Assert.Contains(workoutPlan.GetIndexes(), i => i.GetDatabaseName() == DbUniqueConstraintNames.WorkoutPlansMemberIdVersion && i.IsUnique && i.GetFilter() == "[Active] = 1");

		var workoutItem = model.FindEntityType(typeof(WorkoutItem))!;
		Assert.Equal(30, workoutItem.FindProperty(nameof(WorkoutItem.Split))!.GetMaxLength());
		Assert.Equal(300, workoutItem.FindProperty(nameof(WorkoutItem.Notes))!.GetMaxLength());

		// UnitCheckIn
		var checkIn = model.FindEntityType(typeof(UnitCheckIn))!;
		Assert.Equal("UnitCheckIns", checkIn.GetTableName());
		Assert.Contains(checkIn.GetIndexes(), i => i.GetDatabaseName() == DbUniqueConstraintNames.UnitCheckInsUnitIdMemberIdLocalDate && i.IsUnique);

		// TimelineEntry, IdempotencyRecord, PaymentOutboxMessage, RefreshToken
		var timeline = model.FindEntityType(typeof(TimelineEntry))!;
		Assert.Equal("TimelineEntries", timeline.GetTableName());

		var idempotency = model.FindEntityType(typeof(IdempotencyRecord))!;
		Assert.Equal(200, idempotency.FindProperty(nameof(IdempotencyRecord.StatusCode))!.GetDefaultValue());
		Assert.Contains(idempotency.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual([nameof(IdempotencyRecord.Key)]));

		var outbox = model.FindEntityType(typeof(PaymentOutboxMessage))!;
		Assert.True(outbox.FindProperty(nameof(PaymentOutboxMessage.RowVersion))!.IsConcurrencyToken);
		Assert.Equal(256, outbox.FindProperty(nameof(PaymentOutboxMessage.LastError))!.GetMaxLength());

		var refresh = model.FindEntityType(typeof(RefreshToken))!;
		Assert.True(refresh.FindProperty(nameof(RefreshToken.RowVersion))!.IsConcurrencyToken);
		Assert.Contains(refresh.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual([nameof(RefreshToken.TokenHash)]));
		Assert.Single(refresh.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(ApplicationUser) && fk.DeleteBehavior == DeleteBehavior.Cascade);
	}

	[Fact]
	public void AcademyDbContext_ModelHasNoPendingChanges()
	{
		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=TraininApp_ModelAudit;Trusted_Connection=True;")
			.Options;

		using var db = new AcademyDbContext(options);

		Assert.False(db.Database.HasPendingModelChanges());
	}
}