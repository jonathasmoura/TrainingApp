using System.Linq.Expressions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Members;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class ChangeMemberHomeUnitHandlerTests
{
	private static readonly DateTimeOffset FixedNow = new(2026, 6, 15, 15, 0, 0, TimeSpan.Zero);
	private static readonly DateOnly FixedLocalDate = new(2026, 6, 15);

	[Fact]
	public async Task Handle_ValidTransfer_UpdatesMemberAndEnrollmentRegistersTimelineAndCommits()
	{
		var sourceUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Zona Sul", "22333444000192");
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: sourceUnit.Id);
		var enrollment = new Enrollment(member.Id, Guid.CreateVersion7(), sourceUnit.Id, FixedLocalDate.AddDays(-10), FixedLocalDate.AddDays(20), 310m);
		var paidInstallment = new Installment(enrollment.Id, sourceUnit.Id, 1, FixedLocalDate.AddDays(-10), 310m);
		paidInstallment.Settle(EPaymentMethod.CreditCard, FixedNow.UtcDateTime.AddDays(-10));
		enrollment.Installments.Add(paidInstallment);

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(sourceUnit, targetUnit);
		var enrollmentRepo = new FakeEnrollmentRepository(enrollment);
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();
		var performerId = Guid.CreateVersion7();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(member.Id, targetUnit.Id, performerId),
			CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.NotNull(result.Value);
		Assert.Equal(member.Id, result.Value.MemberId);
		Assert.Equal(sourceUnit.Id, result.Value.PreviousHomeUnitId);
		Assert.Equal(targetUnit.Id, result.Value.CurrentHomeUnitId);
		Assert.True(result.Value.EnrollmentUpdated);
		Assert.True(result.Value.Changed);
		Assert.Equal(targetUnit.Id, member.HomeUnitId);
		Assert.Equal(targetUnit.Id, enrollment.HomeUnitId);
		Assert.Equal(sourceUnit.Id, paidInstallment.UnitId);
		Assert.Equal(EInstallmentStatus.Paid, paidInstallment.Status);

		var entry = Assert.Single(timeline.TransferredEvents);
		Assert.Equal((member.Id, sourceUnit.Id, targetUnit.Id, performerId), entry);
		Assert.Equal(1, uow.SaveChangesCalls);
	}

	[Fact]
	public async Task Handle_TargetUnitNotFound_ReturnsFailureAndDoesNotCommit()
	{
		var sourceUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: sourceUnit.Id);

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(sourceUnit);
		var enrollmentRepo = new FakeEnrollmentRepository();
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(member.Id, Guid.CreateVersion7()),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.NotFound", result.Error!.Code);
		Assert.Empty(timeline.TransferredEvents);
		Assert.Equal(0, uow.SaveChangesCalls);
	}

	[Fact]
	public async Task Handle_TargetUnitInactive_ReturnsConflictFailureAndDoesNotCommit()
	{
		var sourceUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Zona Sul", "22333444000192");
		targetUnit.Deactivate(FixedNow.UtcDateTime);
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: sourceUnit.Id);

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(sourceUnit, targetUnit);
		var enrollmentRepo = new FakeEnrollmentRepository();
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(member.Id, targetUnit.Id),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("AcademyUnit.Inactive", result.Error!.Code);
		Assert.Equal(sourceUnit.Id, member.HomeUnitId);
		Assert.Empty(timeline.TransferredEvents);
		Assert.Equal(0, uow.SaveChangesCalls);
	}

	[Fact]
	public async Task Handle_SameTargetUnitAsCurrent_IsIdempotentWithoutTimelineOrCommit()
	{
		var currentUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: currentUnit.Id);
		var updatedAtBefore = member.UpdatedAt;

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(currentUnit);
		var enrollmentRepo = new FakeEnrollmentRepository();
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(member.Id, currentUnit.Id),
			CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.NotNull(result.Value);
		Assert.False(result.Value.Changed);
		Assert.Equal(updatedAtBefore, member.UpdatedAt);
		Assert.Empty(timeline.TransferredEvents);
		Assert.Equal(0, uow.SaveChangesCalls);
	}

	[Fact]
	public async Task Handle_MemberNotFound_ReturnsFailureAndDoesNotCommit()
	{
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Zona Sul", "22333444000192");

		var memberRepo = new FakeMemberRepository();
		var unitRepo = new FakeAcademyUnitRepository(targetUnit);
		var enrollmentRepo = new FakeEnrollmentRepository();
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(Guid.CreateVersion7(), targetUnit.Id),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Member.NotFound", result.Error!.Code);
		Assert.Empty(timeline.TransferredEvents);
		Assert.Equal(0, uow.SaveChangesCalls);
	}
	[Fact]
	public async Task Handle_FrozenEnrollment_ReturnsTransferConflictFailureAndDoesNotCommit()
	{
		var sourceUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Zona Sul", "22333444000192");
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: sourceUnit.Id);
		var frozenEnrollment = new Enrollment(member.Id, Guid.CreateVersion7(), sourceUnit.Id, FixedLocalDate.AddDays(-10), FixedLocalDate.AddDays(20), 310m);
		frozenEnrollment.Freeze(FixedLocalDate.AddDays(-2));

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(sourceUnit, targetUnit);
		var enrollmentRepo = new FakeEnrollmentRepository(frozenEnrollment);
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(member.Id, targetUnit.Id),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Member.TransferConflict", result.Error!.Code);
		Assert.Equal(sourceUnit.Id, member.HomeUnitId);
		Assert.Equal(sourceUnit.Id, frozenEnrollment.HomeUnitId);
		Assert.Empty(timeline.TransferredEvents);
		Assert.Equal(0, uow.SaveChangesCalls);
	}

	[Fact]
	public async Task Handle_OverdueInstallment_ReturnsTransferConflictFailureAndDoesNotCommit()
	{
		var sourceUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Zona Sul", "22333444000192");
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: sourceUnit.Id);
		var enrollment = new Enrollment(member.Id, Guid.CreateVersion7(), sourceUnit.Id, FixedLocalDate.AddDays(-20), FixedLocalDate.AddDays(10), 310m);
		var overdueInstallment = new Installment(enrollment.Id, sourceUnit.Id, 1, FixedLocalDate.AddDays(-5), 310m);
		overdueInstallment.MarkAsOverdue(FixedLocalDate, FixedNow.UtcDateTime);
		enrollment.Installments.Add(overdueInstallment);

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(sourceUnit, targetUnit);
		var enrollmentRepo = new FakeEnrollmentRepository(enrollment);
		var timeline = new FakeTimelineService();
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		var result = await handler.Handle(
			new ChangeMemberHomeUnitCommand(member.Id, targetUnit.Id),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("Member.TransferConflict", result.Error!.Code);
		Assert.Equal(sourceUnit.Id, member.HomeUnitId);
		Assert.Equal(sourceUnit.Id, enrollment.HomeUnitId);
		Assert.Empty(timeline.TransferredEvents);
		Assert.Equal(0, uow.SaveChangesCalls);
	}

	[Fact]
	public async Task Handle_WhenTimelineServiceThrows_PropagatesExceptionAndDoesNotCallSaveChanges()
	{
		var sourceUnit = new AcademyUnit("UNIT-A", "Unidade Centro", "11222333000181");
		var targetUnit = new AcademyUnit("UNIT-B", "Unidade Zona Sul", "22333444000192");
		var member = new Member(Guid.CreateVersion7(), "Maria Silva", "12345678901", new DateOnly(1994, 3, 20), homeUnitId: sourceUnit.Id);

		var memberRepo = new FakeMemberRepository(member);
		var unitRepo = new FakeAcademyUnitRepository(sourceUnit, targetUnit);
		var enrollmentRepo = new FakeEnrollmentRepository();
		var timeline = new FakeTimelineService { ThrowOnAddTransfer = true };
		var uow = new FakeUnitOfWork();

		var handler = CreateHandler(memberRepo, unitRepo, enrollmentRepo, timeline, uow);

		await Assert.ThrowsAsync<InvalidOperationException>(() =>
			handler.Handle(new ChangeMemberHomeUnitCommand(member.Id, targetUnit.Id), CancellationToken.None));

		Assert.Equal(0, uow.SaveChangesCalls);
	}

	private static ChangeMemberHomeUnitHandler CreateHandler(
		FakeMemberRepository memberRepo,
		FakeAcademyUnitRepository unitRepo,
		FakeEnrollmentRepository enrollmentRepo,
		FakeTimelineService timeline,
		FakeUnitOfWork uow)
		=> new(
			memberRepo,
			unitRepo,
			enrollmentRepo,
			new MemberTransferDomainService(),
			timeline,
			uow,
			new PassThroughAcademyUnitConcurrencyService(),
			new FixedTimeProvider(FixedNow));

	private sealed class PassThroughAcademyUnitConcurrencyService : IAcademyUnitConcurrencyService
	{
		public Task<TResult> ExecuteWithUnitLocksAsync<TResult>(
			IEnumerable<Guid> unitIds,
			Func<CancellationToken, Task<TResult>> action,
			CancellationToken cancellationToken = default)
			=> action(cancellationToken);
	}

	private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}

	private sealed class FakeUnitOfWork : IUnitOfWork
	{
		public int SaveChangesCalls { get; private set; }

		public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
		{
			SaveChangesCalls++;
			return Task.FromResult(1);
		}
	}

	private sealed class FakeTimelineService : ITimelineService
	{
		public bool ThrowOnAddTransfer { get; init; }
		public List<(Guid MemberId, Guid FromUnitId, Guid ToUnitId, Guid? PerformedByUserId)> TransferredEvents { get; } = [];

		public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken)
		{
			if (ThrowOnAddTransfer)
				throw new InvalidOperationException("Falha simulada ao gravar timeline.");

			TransferredEvents.Add((memberId, fromUnitId, toUnitId, performedByUserId));
			return Task.CompletedTask;
		}

		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
		public Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
		public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
	}

	private sealed class FakeMemberRepository(params Member[] initial) : IMemberRepository
	{
		private readonly Dictionary<Guid, Member> items = initial.ToDictionary(m => m.Id);
		public Task<PagedResult<Member>> ListPagedAsync(int page, int pageSize, bool? active = null, bool? parQSigned = null, string? search = null, Guid? homeUnitId = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

		public Task<Member?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(items.TryGetValue(id, out var member) && member.Active ? member : null);

		public Task<Member?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(items.GetValueOrDefault(id));

		public void Add(Member entity) => items[entity.Id] = entity;
		public void Update(Member entity) => items[entity.Id] = entity;
		public void Remove(Member member) => items.Remove(member.Id);
		public Task<bool> ExistsAsync(Expression<Func<Member, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<IReadOnlyList<Member>> ListAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<PagedResult<Member>> ListPagedAsync(int page, int pageSize, bool? active = null, bool? parQSigned = null, string? search = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeMemberId = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> HasActiveEnrollmentsOrPendingInstallmentsAsync(Guid memberId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<Guid?> GetHomeUnitIdAsync(Guid memberId, CancellationToken cancellationToken = default)
			=> Task.FromResult(items.TryGetValue(memberId, out var m) ? (Guid?)m.HomeUnitId : null);
	}

	private sealed class FakeAcademyUnitRepository(params AcademyUnit[] initial) : IAcademyUnitRepository
	{
		private readonly Dictionary<Guid, AcademyUnit> items = initial.ToDictionary(u => u.Id);

		public Task<AcademyUnit?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(items.TryGetValue(id, out var unit) && unit.Active ? unit : null);

		public Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult(items.GetValueOrDefault(id));

		public void Add(AcademyUnit entity) => items[entity.Id] = entity;
		public void Update(AcademyUnit entity) => items[entity.Id] = entity;
		public Task<bool> ExistsAsync(Expression<Func<AcademyUnit, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> ExistsCodeAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> ExistsTaxIdAsync(string normalizedTaxId, Guid? excludeId = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> HasActiveDependenciesAsync(Guid unitId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> TryDeactivateIfNoActiveDependenciesAsync(AcademyUnit unit, DateTime utcNow, CancellationToken cancellationToken = default) => throw new NotImplementedException();
	}

	private sealed class FakeEnrollmentRepository(params Enrollment[] initial) : IEnrollmentRepository
	{
		private readonly List<Enrollment> items = [.. initial];

		public Task<Enrollment?> GetOngoingWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
		{
			var enrollment = items.FirstOrDefault(e =>
				e.MemberId == memberId &&
				e.Active &&
				e.Status is EEnrollmentStatus.Active or EEnrollmentStatus.Pending or EEnrollmentStatus.Frozen);

			return Task.FromResult(enrollment);
		}

		public Task<Enrollment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(items.FirstOrDefault(e => e.Id == id));
		public void Add(Enrollment entity) => items.Add(entity);
		public void Update(Enrollment entity) { }
		public Task<bool> ExistsAsync(Expression<Func<Enrollment, bool>> predicate, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<Enrollment?> GetWithInstallmentsAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<bool> HasOngoingEnrollmentAsync(Guid memberId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<EnrollmentDto?> GetDetailsByIdAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<Enrollment?> GetActiveWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<PagedResult<EnrollmentSummaryDto>> ListPagedAsync(int page, int pageSize, Guid? memberId = null, Guid? homeUnitId = null, EEnrollmentStatus? status = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<List<Enrollment>> GetActiveCandidatesForExpirationAsync(DateOnly maxCandidateLocalDate, int batchSize = 200, CancellationToken cancellationToken = default) => throw new NotImplementedException();
		public Task<(Guid HomeUnitId, Guid MemberId)?> GetUnitIdsAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
			=> Task.FromResult<(Guid HomeUnitId, Guid MemberId)?>(null);
	}
}