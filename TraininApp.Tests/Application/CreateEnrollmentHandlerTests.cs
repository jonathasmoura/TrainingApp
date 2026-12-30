using System.Linq.Expressions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Features.Members;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class CreateEnrollmentHandlerTests
{
	[Fact]
	public async Task Handle_UsesUnitLocalDateFromTimeProvider_WhenUtcHasAlreadyCrossedMidnight()
	{
		// 2026-05-11 01:30:00 UTC corresponde a 2026-05-10 22:30:00 em America/Sao_Paulo (-03:00).
		var utcNow = new DateTimeOffset(2026, 5, 11, 1, 30, 0, TimeSpan.Zero);
		var expectedLocalDate = new DateOnly(2026, 5, 10);

		var unit = new AcademyUnit("SP-01", "Unidade Paulista", "11222333000181", "America/Sao_Paulo");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Trimestral", monthlyBaseAmount: 180m, enrollmentFee: 40m, durationMonths: 3, daysPerWeek: 5);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(
			MemberId: member.Id,
			PlanId: plan.Id,
			HomeUnitId: null,
			StartDate: expectedLocalDate);

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.NotNull(result.Value);
		Assert.Equal(expectedLocalDate, result.Value!.StartDate);
		Assert.Equal(expectedLocalDate, result.Value.Installments[0].DueDate);
		Assert.Equal(1, harness.UnitOfWork.SaveChangesCount);
		Assert.Single(harness.Timeline.AddedEnrollmentIds);
	}

	[Fact]
	public async Task Handle_AcquiresLocksForBothMemberHomeUnitAndDistinctTargetUnit()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var homeUnit = new AcademyUnit("UNIT-A", "Unidade Origem", "11222333000181");
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Destino", "22333444000192");
		var member = CreateEligibleMember(homeUnit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(homeUnit);
		harness.Units.Add(targetUnit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, targetUnit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.True(result.IsSuccess);
		var lockedBatch = Assert.Single(harness.Concurrency.LockBatches);
		Assert.Equal(2, lockedBatch.Count);
		Assert.Contains(homeUnit.Id, lockedBatch);
		Assert.Contains(targetUnit.Id, lockedBatch);
	}

	[Fact]
	public async Task Handle_AcquiresSingleLock_WhenMemberHomeUnitAndTargetUnitAreIdentical()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var unit = new AcademyUnit("UNIT-A", "Unidade Unica", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, unit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.True(result.IsSuccess);
		var lockedBatch = Assert.Single(harness.Concurrency.LockBatches);
		Assert.Single(lockedBatch);
		Assert.Equal(unit.Id, lockedBatch[0]);
	}

	[Fact]
	public async Task Handle_ReacquiresLockAndUsesUpdatedHomeUnit_WhenMemberIsTransferredConcurrentlyBeforeLock()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var unitA = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade B", "22333444000192");
		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Bimestral", 200m, 25m, 2, 5);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unitA);
		harness.Units.Add(unitB);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		var simulatedConcurrentTransferDone = false;
		harness.Concurrency.OnBeforeExecute = () =>
		{
			if (!simulatedConcurrentTransferDone)
			{
				simulatedConcurrentTransferDone = true;
				member.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
			}
		};

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, HomeUnitId: null, StartDate: new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(2, harness.Concurrency.LockBatches.Count);
		Assert.Equal([unitA.Id], harness.Concurrency.LockBatches[0]);
		Assert.Equal([unitB.Id], harness.Concurrency.LockBatches[1]);

		Assert.Equal(unitB.Id, result.Value!.HomeUnitId);
		Assert.All(result.Value.Installments, inst => Assert.Equal(unitB.Id, inst.UnitId));
		Assert.Equal(1, harness.UnitOfWork.SaveChangesCount);
		Assert.Single(harness.Timeline.AddedEnrollmentIds);
	}

	[Fact]
	public async Task Handle_WhenLockStabilizationLimitExceeded_ReturnsConcurrencyConflictWithoutWritingTimeline()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var unitA = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade B", "22333444000192");
		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unitA);
		harness.Units.Add(unitB);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		// Simula mudança contínua de unidade a cada tentativa de lock
		harness.Concurrency.OnBeforeExecute = () =>
		{
			var nextUnitId = member.HomeUnitId == unitA.Id ? unitB.Id : unitA.Id;
			member.ChangeHomeUnit(nextUnitId, utcNow.UtcDateTime);
		};

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, HomeUnitId: null, StartDate: new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.ConcurrencyConflict", result.Error!.Code);
		Assert.Empty(harness.Enrollments.Added);
		Assert.Empty(harness.Timeline.AddedEnrollmentIds);
		Assert.Equal(0, harness.UnitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task Handle_AssignsTargetUnitIdToAllInstallments_EvenWhenMemberHomeUnitDiffers()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var memberHomeUnit = new AcademyUnit("UNIT-HOME", "Unidade Cadastro", "11222333000181");
		var enrollmentUnit = new AcademyUnit("UNIT-ENR", "Unidade Matricula", "22333444000192");
		var member = CreateEligibleMember(memberHomeUnit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Semestral", 220m, 50m, 6, 5);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(memberHomeUnit);
		harness.Units.Add(enrollmentUnit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, enrollmentUnit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.Equal(enrollmentUnit.Id, result.Value!.HomeUnitId);
		Assert.Equal(6, result.Value.Installments.Count);
		Assert.All(result.Value.Installments, inst => Assert.Equal(enrollmentUnit.Id, inst.UnitId));
	}

	[Fact]
	public async Task Handle_WhenTargetUnitIsInactive_ReturnsFailureAndDoesNotPersistOrWriteTimeline()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var inactiveUnit = new AcademyUnit("UNIT-INA", "Unidade Inativa", "11222333000181");
		inactiveUnit.Deactivate(utcNow.UtcDateTime);

		var member = CreateEligibleMember(inactiveUnit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(inactiveUnit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, inactiveUnit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.BusinessRuleViolation", result.Error!.Code);
		Assert.Empty(harness.Enrollments.Added);
		Assert.Empty(harness.Timeline.AddedEnrollmentIds);
		Assert.Equal(0, harness.UnitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task Handle_WhenMemberBecomesInactiveOnRelockRead_ReturnsFailureAndDoesNotPersistOrWriteTimeline()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var unit = new AcademyUnit("UNIT-A", "Unidade Ativa", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);

		harness.Concurrency.OnBeforeExecute = () => member.Deactivate(utcNow.UtcDateTime);

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, unit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.BusinessRuleViolation", result.Error!.Code);
		Assert.Empty(harness.Enrollments.Added);
		Assert.Empty(harness.Timeline.AddedEnrollmentIds);
		Assert.Equal(0, harness.UnitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task Handle_WhenEnrollmentMemberUniqueConstraintViolationOccurs_ReturnsEnrollmentAlreadyActiveFailure()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var unit = new AcademyUnit("UNIT-A", "Unidade Ativa", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);
		harness.UnitOfWork.ExceptionToThrow = new UniqueConstraintViolationException(
			"Violação de unicidade ao persistir os dados.",
			"IX_Enrollments_MemberId");

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, unit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.AlreadyActive", result.Error!.Code);
	}

	[Fact]
	public async Task Handle_WhenConcurrencyConflictOccursOnSave_ReturnsConcurrencyConflictFailure()
	{
		var utcNow = new DateTimeOffset(2026, 6, 15, 14, 0, 0, TimeSpan.Zero);
		var unit = new AcademyUnit("UNIT-A", "Unidade Ativa", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unit);
		harness.Members.Add(member);
		harness.Plans.Add(plan);
		harness.UnitOfWork.ExceptionToThrow = new ConcurrencyConflictException("Conflito de concorrência.");

		var handler = harness.CreateHandler();
		var command = new CreateEnrollmentCommand(member.Id, plan.Id, unit.Id, new DateOnly(2026, 6, 15));

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.ConcurrencyConflict", result.Error!.Code);
	}

	private static Member CreateEligibleMember(Guid homeUnitId, DateTime utcNow)
	{
		var member = new Member(
			userId: Guid.CreateVersion7(),
			name: "Aluno Teste",
			taxId: "52998224725",
			birthDate: new DateOnly(1994, 4, 12),
			homeUnitId: homeUnitId);
		member.SignParQ(utcNow);
		return member;
	}
	private sealed class TestHarness(DateTimeOffset fixedUtcNow)
	{
		public FakeTimeProvider TimeProvider { get; } = new(fixedUtcNow);
		public FakeMemberRepository Members { get; } = new();
		public FakePlanRepository Plans { get; } = new();
		public FakeAcademyUnitRepository Units { get; } = new();
		public FakeEnrollmentRepository Enrollments { get; } = new();
		public FakeTimelineService Timeline { get; } = new();
		public FakeUnitOfWork UnitOfWork { get; } = new();
		public FakeAcademyUnitConcurrencyService Concurrency { get; } = new();

		public CreateEnrollmentHandler CreateHandler() => new(
			Members,
			Plans,
			Units,
			Enrollments,
			Timeline,
			UnitOfWork,
			new EnrollmentDomainService(),
			Concurrency,
			TimeProvider);
	}

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}

	private sealed class FakeAcademyUnitConcurrencyService : IAcademyUnitConcurrencyService
	{
		public List<IReadOnlyList<Guid>> LockBatches { get; } = [];
		public Action? OnBeforeExecute { get; set; }

		public async Task<TResult> ExecuteWithUnitLocksAsync<TResult>(
			IEnumerable<Guid> unitIds,
			Func<CancellationToken, Task<TResult>> action,
			CancellationToken cancellationToken = default)
		{
			var distinctOrdered = unitIds.Where(id => id != Guid.Empty).Distinct().OrderBy(id => id).ToArray();
			LockBatches.Add(distinctOrdered);
			OnBeforeExecute?.Invoke();
			return await action(cancellationToken);
		}
	}

	private sealed class FakeUnitOfWork : IUnitOfWork
	{
		public int SaveChangesCount { get; private set; }
		public Exception? ExceptionToThrow { get; set; }

		public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		{
			if (ExceptionToThrow is not null)
				throw ExceptionToThrow;

			SaveChangesCount++;
			return Task.FromResult(1);
		}
	}

	private sealed class FakeTimelineService : ITimelineService
	{
		public List<Guid> AddedEnrollmentIds { get; } = [];

		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;

		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken)
		{
			AddedEnrollmentIds.Add(enrollmentId);
			return Task.CompletedTask;
		}

		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<TimelineEntryDto>([], page, pageSize, 0));
		public Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<TimelineEntryDto>([], page, pageSize, 0));
		public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
	}
	private sealed class FakeMemberRepository : IMemberRepository
	{
		private readonly Dictionary<Guid, Member> _items = [];
		public void Add(Member member) => _items[member.Id] = member;
		public void Update(Member member) => _items[member.Id] = member;
		public void Remove(Member member) => _items.Remove(member.Id);
		public Task<Member?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(id, out var m) && m.Active ? m : null);
		public Task<Member?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<IReadOnlyList<Member>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Member>>(_items.Values.ToList());
		public Task<PagedResult<Member>> ListPagedAsync(int page, int pageSize, bool? active = null, bool? parQSigned = null, string? search = null, Guid? homeUnitId = null, CancellationToken cancellationToken = default) => Task.FromResult(new PagedResult<Member>([], page, pageSize, 0));
		public Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeMemberId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> HasActiveEnrollmentsOrPendingInstallmentsAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<Guid?> GetHomeUnitIdAsync(Guid memberId, CancellationToken cancellationToken = default)
			=> Task.FromResult(_items.TryGetValue(memberId, out var m) ? (Guid?)m.HomeUnitId : null);
	}

	private sealed class FakePlanRepository : IPlanRepository
	{
		private readonly Dictionary<Guid, Plan> _items = [];
		public void Add(Plan plan) => _items[plan.Id] = plan;
		public void Update(Plan plan) => _items[plan.Id] = plan;
		public void Remove(Plan plan) => _items.Remove(plan.Id);
		public Task<Plan?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(id, out var p) && p.Active ? p : null);
		public Task<Plan?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<IReadOnlyList<Plan>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Plan>>(_items.Values.ToList());
		public Task<PagedResult<Plan>> ListPagedAsync(int page, int pageSize, bool? active = null, string? search = null, CancellationToken cancellationToken = default) => Task.FromResult(new PagedResult<Plan>([], page, pageSize, 0));
		public Task<bool> ExistsByNameAsync(string name, Guid? excludePlanId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> HasActiveEnrollmentsAsync(Guid planId, CancellationToken cancellationToken = default) => Task.FromResult(false);
	}

	private sealed class FakeAcademyUnitRepository : IAcademyUnitRepository
	{
		private readonly Dictionary<Guid, AcademyUnit> _items = [];
		public void Add(AcademyUnit unit) => _items[unit.Id] = unit;
		public void Update(AcademyUnit unit) => _items[unit.Id] = unit;
		public Task<AcademyUnit?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(id, out var u) && u.Active ? u : null);
		public Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AcademyUnit>>(_items.Values.Where(u => u.Active).ToList());
		public Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, AcademyUnit>>(ids.Where(_items.ContainsKey).Distinct().ToDictionary(id => id, id => _items[id]));
		public Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(id, out var u) && u.Active);
		public Task<bool> ExistsCodeAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> ExistsTaxIdAsync(string normalizedTaxId, Guid? excludeId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> HasActiveDependenciesAsync(Guid unitId, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> TryDeactivateIfNoActiveDependenciesAsync(AcademyUnit unit, DateTime utcNow, CancellationToken cancellationToken = default) => Task.FromResult(false);
	}

	private sealed class FakeEnrollmentRepository : IEnrollmentRepository
	{
		public List<Enrollment> Added { get; } = [];
		public bool HasOngoing { get; set; }

		public void Add(Enrollment enrollment) => Added.Add(enrollment);
		public void Update(Enrollment enrollment) { }
		public Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<Enrollment?>(null);
		public Task<Enrollment?> GetWithInstallmentsAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<Enrollment?>(null);
		public Task<Enrollment?> GetOngoingWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult<Enrollment?>(null);
		public Task<EnrollmentDto?> GetDetailsByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<EnrollmentDto?>(null);
		public Task<Enrollment?> GetActiveWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult<Enrollment?>(null);
		public Task<PagedResult<EnrollmentSummaryDto>> ListPagedAsync(int page, int pageSize, Guid? memberId = null, Guid? homeUnitId = null, EEnrollmentStatus? status = null, CancellationToken cancellationToken = default) => Task.FromResult(new PagedResult<EnrollmentSummaryDto>([], page, pageSize, 0));
		public Task<List<Enrollment>> GetActiveCandidatesForExpirationAsync(DateOnly maxCandidateLocalDate, int batchSize = 200, CancellationToken cancellationToken = default) => Task.FromResult<List<Enrollment>>([]);
		public Task<bool> HasOngoingEnrollmentAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(HasOngoing);
		public Task<(Guid HomeUnitId, Guid MemberId)?> GetUnitIdsAsync(Guid enrollmentId, CancellationToken cancellationToken = default) => Task.FromResult<(Guid HomeUnitId, Guid MemberId)?>(null);
	}
}