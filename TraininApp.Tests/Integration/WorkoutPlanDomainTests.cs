using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.ValueObjects;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class WorkoutPlanDomainTests
{
	private static readonly DateTime FixedUtcNow = new(2026, 12, 17, 13, 0, 0, DateTimeKind.Utc);

	[Fact]
	public void CreateWorkoutPlan_WithValidItemsAndDeterministicClock_Succeeds()
	{
		var memberId = Guid.CreateVersion7();
		var professionalId = Guid.CreateVersion7();
		var exerciseId = Guid.CreateVersion7();
		var startDate = new DateOnly(2026, 12, 17);
		var expirationDate = startDate.AddDays(45);

		var plan = WorkoutPlan.Create(
			memberId,
			professionalId,
			"Hipertrofia Membros Superiores",
			startDate,
			expirationDate,
			[new WorkoutItemInput(exerciseId, "A", 1, 4, 10, 42.5m, 90, "Cadência 2-0-2")],
			version: 1,
			notes: "Progressão de carga semanal",
			utcNow: FixedUtcNow);

		Assert.Equal(memberId, plan.MemberId);
		Assert.Equal(professionalId, plan.ProfessionalId);
		Assert.Equal(1, plan.Version);
		Assert.Equal(EWorkoutPlanStatus.Active, plan.Status);
		Assert.Equal(FixedUtcNow, plan.CreatedAt);
		Assert.Single(plan.Items);
		Assert.Equal(42.5m, plan.Items[0].Weight);
		Assert.Equal(1, plan.Items[0].Order);
		Assert.Equal(FixedUtcNow, plan.Items[0].CreatedAt);
	}

	[Fact]
	public void CreateWorkoutPlan_WithEmptyMemberId_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var validItems = new[] { new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 10, 20m, 60) };

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(Guid.Empty, Guid.CreateVersion7(), "Hipertrofia", startDate, startDate.AddDays(30), validItems, utcNow: FixedUtcNow));
	}

	[Fact]
	public void CreateWorkoutPlan_WithEmptyProfessionalId_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var validItems = new[] { new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 10, 20m, 60) };

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(Guid.CreateVersion7(), Guid.Empty, "Hipertrofia", startDate, startDate.AddDays(30), validItems, utcNow: FixedUtcNow));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void CreateWorkoutPlan_WithVersionLessThanOne_ThrowsDomainException(int invalidVersion)
	{
		var startDate = new DateOnly(2026, 12, 17);
		var validItems = new[] { new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 10, 20m, 60) };

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Hipertrofia", startDate, startDate.AddDays(30), validItems, version: invalidVersion, utcNow: FixedUtcNow));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void CreateWorkoutPlan_WithEmptyGoal_ThrowsDomainException(string invalidGoal)
	{
		var startDate = new DateOnly(2026, 12, 17);
		var validItems = new[] { new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 10, 20m, 60) };

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), invalidGoal, startDate, startDate.AddDays(30), validItems, utcNow: FixedUtcNow));
	}

	[Fact]
	public void CreateWorkoutPlan_WithGoalExceeding200Characters_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var validItems = new[] { new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 10, 20m, 60) };
		var tooLongGoal = new string('A', 201);

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), tooLongGoal, startDate, startDate.AddDays(30), validItems, utcNow: FixedUtcNow));
	}

	[Fact]
	public void CreateWorkoutPlan_WithExpirationBeforeStart_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 20);
		var invalidExpiration = new DateOnly(2026, 12, 19);

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(
				Guid.CreateVersion7(),
				Guid.CreateVersion7(),
				"Força",
				startDate,
				invalidExpiration,
				[new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 10, 20m, 60)],
				utcNow: FixedUtcNow));
	}

	[Fact]
	public void AddItem_DuplicateExerciseInSameSplit_ThrowsDomainException()
	{
		var exerciseId = Guid.CreateVersion7();
		var startDate = new DateOnly(2026, 12, 17);
		var plan = WorkoutPlan.Create(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			"Resistência",
			startDate,
			startDate.AddDays(30),
			[new WorkoutItemInput(exerciseId, "A", 1, 3, 12, 20m, 60)],
			utcNow: FixedUtcNow);

		Assert.Throws<DomainException>(() =>
			plan.AddItem(exerciseId, "a", order: 2, sets: 3, repetitions: 15, weight: 15m, restSeconds: 60, utcNow: FixedUtcNow));
	}

	[Theory]
	[InlineData(0, 3, 10, 10, 60)]
	[InlineData(1, 0, 10, 10, 60)]
	[InlineData(1, 3, 0, 10, 60)]
	[InlineData(1, 3, 10, -5, 60)]
	[InlineData(1, 3, 10, 10, -1)]
	public void AddItem_WithInvalidNumericParameters_ThrowsDomainException(
		int order, int sets, int repetitions, decimal weight, int restSeconds)
	{
		var startDate = new DateOnly(2026, 12, 17);

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(
				Guid.CreateVersion7(),
				Guid.CreateVersion7(),
				"Condicionamento",
				startDate,
				startDate.AddDays(30),
				[new WorkoutItemInput(Guid.CreateVersion7(), "B", order, sets, repetitions, weight, restSeconds)],
				utcNow: FixedUtcNow));
	}

	[Fact]
	public void Update_ActiveWorkoutPlanWithValidItems_UpdatesStateAndItems()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var exercise1 = Guid.CreateVersion7();
		var exercise2 = Guid.CreateVersion7();

		var plan = WorkoutPlan.Create(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			"Objetivo Inicial",
			startDate,
			startDate.AddDays(30),
			[new WorkoutItemInput(exercise1, "A", 1, 3, 12, 20m, 60)],
			utcNow: FixedUtcNow);

		var updatedAt = FixedUtcNow.AddDays(2);
		var newExpiration = startDate.AddDays(45);

		plan.Update(
			"Objetivo Atualizado",
			startDate,
			newExpiration,
			"Nova observação",
			[new WorkoutItemInput(exercise2, "B", 1, 4, 8, 45m, 90, "Pesado")],
			updatedAt);

		Assert.Equal("Objetivo Atualizado", plan.Goal);
		Assert.Equal("Nova observação", plan.Notes);
		Assert.Equal(newExpiration, plan.ExpirationDate);
		Assert.Equal(updatedAt, plan.UpdatedAt);
		Assert.Single(plan.Items);
		Assert.Equal(exercise2, plan.Items[0].ExerciseId);
		Assert.Equal("B", plan.Items[0].Split);
		Assert.Equal(45m, plan.Items[0].Weight);
	}

	[Fact]
	public void Update_WithEmptyItemsCollection_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var plan = WorkoutPlan.Create(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			"Objetivo Inicial",
			startDate,
			startDate.AddDays(30),
			[new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 12, 20m, 60)],
			utcNow: FixedUtcNow);

		Assert.Throws<DomainException>(() =>
			plan.Update("Novo Objetivo", startDate, startDate.AddDays(30), null, [], FixedUtcNow.AddHours(1)));
	}

	[Fact]
	public void SupersedeAndClose_MakeWorkoutPlanImmutable()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var exercise1 = Guid.CreateVersion7();
		var exercise2 = Guid.CreateVersion7();

		var supersededPlan = WorkoutPlan.Create(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			"Fase 1",
			startDate,
			startDate.AddDays(30),
			[new WorkoutItemInput(exercise1, "A", 1, 3, 12, 30m, 60)],
			utcNow: FixedUtcNow);

		var supersededAt = FixedUtcNow.AddDays(15);
		supersededPlan.Supersede(supersededAt);

		Assert.Equal(EWorkoutPlanStatus.Superseded, supersededPlan.Status);
		Assert.Equal(supersededAt, supersededPlan.ClosedAt);
		Assert.Equal(supersededAt, supersededPlan.UpdatedAt);

		Assert.Throws<DomainException>(() =>
			supersededPlan.Update(
				"Tentativa de Alteração",
				startDate,
				startDate.AddDays(40),
				null,
				[new WorkoutItemInput(exercise2, "A", 1, 4, 8, 50m, 90, null)],
				supersededAt.AddMinutes(5)));

		var closedPlan = WorkoutPlan.Create(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			"Fase 2",
			startDate,
			startDate.AddDays(30),
			[new WorkoutItemInput(exercise1, "A", 1, 3, 12, 30m, 60)],
			utcNow: FixedUtcNow);
		closedPlan.Close(supersededAt);

		Assert.Equal(EWorkoutPlanStatus.Closed, closedPlan.Status);
		Assert.Throws<DomainException>(() => closedPlan.Supersede(supersededAt.AddMinutes(1)));
		Assert.Throws<DomainException>(() => closedPlan.Close(supersededAt.AddMinutes(2)));
	}

	[Fact]
	public void Update_WhenAnyNewItemIsInvalid_LeavesAggregateCompletelyUnchanged()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var originalExercise = Guid.CreateVersion7();
		var newExercise = Guid.CreateVersion7();

		var plan = WorkoutPlan.Create(
			Guid.CreateVersion7(),
			Guid.CreateVersion7(),
			"Objetivo Original",
			startDate,
			startDate.AddDays(30),
			[new WorkoutItemInput(originalExercise, "A", 1, 3, 12, 30m, 60, "Item Original")],
			notes: "Nota Original",
			utcNow: FixedUtcNow);
		var originalItemId = plan.Items[0].Id;

		Assert.Throws<DomainException>(() =>
			plan.Update(
				"Objetivo Alterado",
				startDate.AddDays(1),
				startDate.AddDays(60),
				"Nota Alterada",
				[
					new WorkoutItemInput(newExercise, "A", 1, 4, 10, 40m, 60, null),
					new WorkoutItemInput(Guid.CreateVersion7(), "A", 2, 0, 10, 40m, 60, null)
				],
				FixedUtcNow.AddHours(1)));

		Assert.Equal("Objetivo Original", plan.Goal);
		Assert.Equal("Nota Original", plan.Notes);
		Assert.Equal(startDate, plan.StartDate);
		Assert.Equal(startDate.AddDays(30), plan.ExpirationDate);
		Assert.Null(plan.UpdatedAt);
		Assert.Single(plan.Items);
		Assert.Equal(originalItemId, plan.Items[0].Id);
		Assert.Equal(originalExercise, plan.Items[0].ExerciseId);
	}

	[Fact]
	public void CreateWorkoutPlan_WithoutItems_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);

		Assert.Throws<DomainException>(() =>
			WorkoutPlan.Create(
				Guid.CreateVersion7(),
				Guid.CreateVersion7(),
				"Ficha Vazia",
				startDate,
				startDate.AddDays(30),
				[],
				utcNow: FixedUtcNow));
	}

	[Fact]
	public void AddItem_DuplicateOrderInSameSplit_ThrowsDomainException()
	{
		var startDate = new DateOnly(2026, 12, 17);
		var plan = WorkoutPlan.Create(
		Guid.CreateVersion7(),
		Guid.CreateVersion7(),
		"Hipertrofia",
		startDate,
		startDate.AddDays(30),
		[new WorkoutItemInput(Guid.CreateVersion7(), "A", 1, 3, 12, 20m, 60)],
		utcNow: FixedUtcNow);
		Assert.Throws<DomainException>(() =>
		plan.AddItem(Guid.CreateVersion7(), "a", order: 1, sets: 4, repetitions: 10, weight: 30m, restSeconds: 60, utcNow: FixedUtcNow));
	}
}