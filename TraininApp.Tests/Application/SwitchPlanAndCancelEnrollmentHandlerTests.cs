using System.Linq.Expressions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Features.Members;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class SwitchPlanAndCancelEnrollmentHandlerTests
{
	[Fact]
	public async Task SwitchPlan_ReacquiresLocksAndUsesUpdatedUnit_WhenTransferredConcurrentlyBeforeLock()
	{
		var utcNow = new DateTimeOffset(2026, 7, 10, 15, 0, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 7, 10);

		var unitA = new AcademyUnit("UNIT-A", "Unidade Origem", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade Destino", "22333444000192");
		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);

		var currentPlan = new Plan("Plano Atual", 180m, 0m, 3, 5);
		var newPlan = new Plan("Plano Novo", 240m, 50m, 6, 7);

		var enrollment = new Enrollment(member.Id, currentPlan.Id, unitA.Id, todayLocal, todayLocal.AddMonths(3), 180m);
		var paidInstallment = new Installment(enrollment.Id, unitA.Id, 1, todayLocal, 180m);
		paidInstallment.Settle(EPaymentMethod.Pix, utcNow.UtcDateTime);
		var overdueInstallment = new Installment(enrollment.Id, unitA.Id, 2, todayLocal.AddDays(-5), 180m);
		overdueInstallment.MarkAsOverdue(todayLocal, utcNow.UtcDateTime);
		var pendingInstallment = new Installment(enrollment.Id, unitA.Id, 3, todayLocal.AddMonths(1), 180m);

		enrollment.Installments.Add(paidInstallment);
		enrollment.Installments.Add(overdueInstallment);
		enrollment.Installments.Add(pendingInstallment);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unitA);
		harness.Units.Add(unitB);
		harness.Members.Add(member);
		harness.Plans.Add(currentPlan);
		harness.Plans.Add(newPlan);
		harness.Enrollments.Seed(enrollment);

		// Simula transferência concorrente concluída exatamente antes da primeira tentativa de lock: A -> B
		var transferExecuted = false;
		harness.Concurrency.OnBeforeExecute = () =>
		{
			if (!transferExecuted)
			{
				transferExecuted = true;
				member.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
				enrollment.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
			}
		};

		var handler = harness.CreateSwitchPlanHandler();
		var command = new SwitchPlanCommand(enrollment.Id, newPlan.Id, StartDate: todayLocal, WaiveEnrollmentFee: false);

		var result = await handler.Handle(command, CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(2, harness.Concurrency.LockBatches.Count);
		Assert.Equal([unitA.Id], harness.Concurrency.LockBatches[0]);
		Assert.Equal([unitB.Id], harness.Concurrency.LockBatches[1]);

		// Nova matrícula e todas as novas parcelas pertencem à unidade estabilizada B
		Assert.Equal(unitB.Id, result.Value!.HomeUnitId);
		Assert.Equal(6, result.Value.Installments.Count);
		Assert.All(result.Value.Installments, inst => Assert.Equal(unitB.Id, inst.UnitId));

		// Parcelas históricas (Paid e Overdue) da matrícula encerrada preservam unitA.Id intacto
		Assert.Equal(EEnrollmentStatus.Closed, enrollment.Status);
		Assert.Equal(unitA.Id, paidInstallment.UnitId);
		Assert.Equal(EInstallmentStatus.Paid, paidInstallment.Status);
		Assert.Equal(unitA.Id, overdueInstallment.UnitId);
		Assert.Equal(EInstallmentStatus.Overdue, overdueInstallment.Status);
		Assert.Equal(EInstallmentStatus.Canceled, pendingInstallment.Status);
	}

	[Fact]
	public async Task SwitchPlan_WhenLockStabilizationLimitExceeded_ReturnsConcurrencyConflictWithoutWritingTimeline()
	{
		var utcNow = new DateTimeOffset(2026, 7, 10, 15, 0, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 7, 10);

		var unitA = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade B", "22333444000192");
		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var currentPlan = new Plan("Plano Atual", 180m, 0m, 3, 5);
		var newPlan = new Plan("Plano Novo", 240m, 0m, 6, 7);
		var enrollment = new Enrollment(member.Id, currentPlan.Id, unitA.Id, todayLocal, todayLocal.AddMonths(3), 180m);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unitA);
		harness.Units.Add(unitB);
		harness.Members.Add(member);
		harness.Plans.Add(currentPlan);
		harness.Plans.Add(newPlan);
		harness.Enrollments.Seed(enrollment);

		harness.Concurrency.OnBeforeExecute = () =>
		{
			var nextUnitId = enrollment.HomeUnitId == unitA.Id ? unitB.Id : unitA.Id;
			member.ChangeHomeUnit(nextUnitId, utcNow.UtcDateTime);
			enrollment.ChangeHomeUnit(nextUnitId, utcNow.UtcDateTime);
		};

		var handler = harness.CreateSwitchPlanHandler();
		var result = await handler.Handle(new SwitchPlanCommand(enrollment.Id, newPlan.Id, todayLocal), CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.ConcurrencyConflict", result.Error!.Code);
		Assert.Equal(EEnrollmentStatus.Active, enrollment.Status);
		Assert.Empty(harness.Enrollments.Added);
		Assert.Empty(harness.Timeline.UpdatedEnrollmentIds);
		Assert.Empty(harness.Timeline.CreatedEnrollmentIds);
		Assert.Equal(0, harness.UnitOfWork.SaveChangesCount);
	}

	[Fact]
	public async Task CancelEnrollment_ReacquiresLocksAndGeneratesCancellationFeeOnUpdatedUnit_PreservingHistoricalInstallments()
	{
		var utcNow = new DateTimeOffset(2026, 7, 10, 15, 0, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 7, 10);

		var unitA = new AcademyUnit("UNIT-A", "Unidade Origem", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade Destino", "22333444000192");
		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Fidelidade", 200m, 0m, 6, 5, EPlanAccessScope.SingleUnit, lockInMonths: 6, cancellationFeePercentage: 25m);

		var enrollment = new Enrollment(member.Id, plan.Id, unitA.Id, todayLocal, todayLocal.AddMonths(6), 200m);
		var paidInUnitA = new Installment(enrollment.Id, unitA.Id, 1, todayLocal, 200m);
		paidInUnitA.Settle(EPaymentMethod.CreditCard, utcNow.UtcDateTime);
		enrollment.Installments.Add(paidInUnitA);

		for (var n = 2; n <= 5; n++)
		{
			enrollment.Installments.Add(new Installment(enrollment.Id, unitA.Id, n, todayLocal.AddMonths(n - 1), 200m));
		}

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unitA);
		harness.Units.Add(unitB);
		harness.Members.Add(member);
		harness.Plans.Add(plan);
		harness.Enrollments.Seed(enrollment);

		// Transferência A -> B concluída antes do primeiro lock de CancelEnrollment
		var transferExecuted = false;
		harness.Concurrency.OnBeforeExecute = () =>
		{
			if (!transferExecuted)
			{
				transferExecuted = true;
				member.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
				enrollment.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
			}
		};

		var handler = harness.CreateCancelEnrollmentHandler();
		var result = await handler.Handle(new CancelEnrollmentCommand(enrollment.Id, "Mudança"), CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(2, harness.Concurrency.LockBatches.Count);
		Assert.Equal([unitA.Id], harness.Concurrency.LockBatches[0]);
		Assert.Equal([unitB.Id], harness.Concurrency.LockBatches[1]);

		// Parcela paga na unidade A preserva unitA.Id; multa rescisória (25% de 800 = 200) nasce vinculada à unidade B
		Assert.Equal(unitA.Id, paidInUnitA.UnitId);
		Assert.Equal(EInstallmentStatus.Paid, paidInUnitA.Status);

		var feeInstallment = Assert.Single(enrollment.Installments, i => i.IsCancellationFee);
		Assert.Equal(unitB.Id, feeInstallment.UnitId);
		Assert.Equal(200m, feeInstallment.Amount);
		Assert.Equal(todayLocal, feeInstallment.DueDate);
		Assert.Equal(1, harness.UnitOfWork.SaveChangesCount);
		Assert.Single(harness.Timeline.CancelledEnrollmentIds);
	}

	[Fact]
	public async Task CancelEnrollment_WhenLockStabilizationLimitExceeded_ReturnsConcurrencyConflictWithoutWritingTimeline()
	{
		var utcNow = new DateTimeOffset(2026, 7, 10, 15, 0, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 7, 10);

		var unitA = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade B", "22333444000192");
		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Fidelidade", 200m, 0m, 6, 5, EPlanAccessScope.SingleUnit, lockInMonths: 6, cancellationFeePercentage: 25m);
		var enrollment = new Enrollment(member.Id, plan.Id, unitA.Id, todayLocal, todayLocal.AddMonths(6), 200m);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unitA);
		harness.Units.Add(unitB);
		harness.Members.Add(member);
		harness.Plans.Add(plan);
		harness.Enrollments.Seed(enrollment);

		harness.Concurrency.OnBeforeExecute = () =>
		{
			var nextUnitId = enrollment.HomeUnitId == unitA.Id ? unitB.Id : unitA.Id;
			member.ChangeHomeUnit(nextUnitId, utcNow.UtcDateTime);
			enrollment.ChangeHomeUnit(nextUnitId, utcNow.UtcDateTime);
		};

		var handler = harness.CreateCancelEnrollmentHandler();
		var result = await handler.Handle(new CancelEnrollmentCommand(enrollment.Id, "Cancelamento"), CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Enrollment.ConcurrencyConflict", result.Error!.Code);
		Assert.Equal(EEnrollmentStatus.Active, enrollment.Status);
		Assert.Empty(harness.Timeline.CancelledEnrollmentIds);
		Assert.Equal(0, harness.UnitOfWork.SaveChangesCount);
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

		public SwitchPlanHandler CreateSwitchPlanHandler() => new(
			Enrollments,
			Members,
			Plans,
			Units,
			Timeline,
			UnitOfWork,
			new EnrollmentDomainService(),
			Concurrency,
			TimeProvider);

		public CancelEnrollmentHandler CreateCancelEnrollmentHandler() => new(
			Enrollments,
			Members,
			Plans,
			Units,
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
		public List<Guid> CreatedEnrollmentIds { get; } = [];
		public List<Guid> UpdatedEnrollmentIds { get; } = [];
		public List<Guid> CancelledEnrollmentIds { get; } = [];

		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;

		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken)
		{
			CreatedEnrollmentIds.Add(enrollmentId);
			return Task.CompletedTask;
		}

		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken)
		{
			UpdatedEnrollmentIds.Add(enrollmentId);
			return Task.CompletedTask;
		}

		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken)
		{
			CancelledEnrollmentIds.Add(enrollmentId);
			return Task.CompletedTask;
		}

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
		public Task<Guid?> GetHomeUnitIdAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(memberId, out var m) ? (Guid?)m.HomeUnitId : null);
		public Task<IReadOnlyList<Member>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Member>>(_items.Values.ToList());
		public Task<PagedResult<Member>> ListPagedAsync(int page, int pageSize, bool? active = null, bool? parQSigned = null, string? search = null, Guid? homeUnitId = null, CancellationToken cancellationToken = default) => Task.FromResult(new PagedResult<Member>([], page, pageSize, 0));
		public Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeMemberId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> HasActiveEnrollmentsOrPendingInstallmentsAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(false);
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
		private readonly Dictionary<Guid, Enrollment> _items = [];
		public List<Enrollment> Added { get; } = [];

		public void Seed(Enrollment enrollment) => _items[enrollment.Id] = enrollment;

		public void Add(Enrollment enrollment)
		{
			_items[enrollment.Id] = enrollment;
			Added.Add(enrollment);
		}

		public void Update(Enrollment enrollment) => _items[enrollment.Id] = enrollment;
		public Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<Enrollment?> GetWithInstallmentsAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<Enrollment?> GetOngoingWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(_items.Values.FirstOrDefault(e => e.MemberId == memberId && e.Status is EEnrollmentStatus.Active or EEnrollmentStatus.Pending or EEnrollmentStatus.Frozen));
		public Task<EnrollmentDto?> GetDetailsByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<EnrollmentDto?>(null);
		public Task<Enrollment?> GetActiveWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(_items.Values.FirstOrDefault(e => e.MemberId == memberId && e.Status == EEnrollmentStatus.Active));
		public Task<PagedResult<EnrollmentSummaryDto>> ListPagedAsync(int page, int pageSize, Guid? memberId = null, Guid? homeUnitId = null, EEnrollmentStatus? status = null, CancellationToken cancellationToken = default) => Task.FromResult(new PagedResult<EnrollmentSummaryDto>([], page, pageSize, 0));
		public Task<List<Enrollment>> GetActiveCandidatesForExpirationAsync(DateOnly maxCandidateLocalDate, int batchSize = 200, CancellationToken cancellationToken = default) => Task.FromResult<List<Enrollment>>([]);
		public Task<bool> HasOngoingEnrollmentAsync(Guid memberId, CancellationToken cancellationToken = default) => Task.FromResult(_items.Values.Any(e => e.MemberId == memberId && e.Status is EEnrollmentStatus.Active or EEnrollmentStatus.Frozen));
		public Task<(Guid HomeUnitId, Guid MemberId)?> GetUnitIdsAsync(Guid enrollmentId, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(enrollmentId, out var e) ? ((Guid HomeUnitId, Guid MemberId)?)(e.HomeUnitId, e.MemberId) : null);
	}
}