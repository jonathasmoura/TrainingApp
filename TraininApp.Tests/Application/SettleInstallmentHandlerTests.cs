using System.Linq.Expressions;
using System.Reflection;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Features.Members;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class SettleInstallmentHandlerTests
{
	[Fact]
	public async Task Handle_ST11_PendingInstallmentInUnitAAfterTransferToB_SettlesPreservingUnitA()
	{
		var utcNow = new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 8, 20);

		var unitA = new AcademyUnit("UNIT-A", "Unidade Origem A", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade Destino B", "22333444000192");

		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Semestral", 200m, 0m, 6, 5);
		var enrollment = new Enrollment(member.Id, plan.Id, unitA.Id, todayLocal, todayLocal.AddMonths(6), 200m);

		var pendingInUnitA = new Installment(enrollment.Id, unitA.Id, 1, todayLocal.AddDays(5), 200m);
		SetEnrollmentNavigation(pendingInUnitA, enrollment);

		// Transferência posterior para Unidade B
		member.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
		enrollment.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);

		var harness = new TestHarness(utcNow);
		harness.Installments.Seed(pendingInUnitA);
		harness.InstallmentReads.Seed(BuildDetailDto(pendingInUnitA, enrollment, member, plan, unitA));

		var handler = harness.CreateHandler();
		var result = await handler.Handle(
			new SettleInstallmentCommand(pendingInUnitA.Id, EPaymentMethod.CreditCard, "key-st11"),
			CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(unitA.Id, pendingInUnitA.UnitId);
		Assert.Equal(EInstallmentStatus.Paid, pendingInUnitA.Status);
		Assert.Equal(unitA.Id, result.Value!.UnitId);
		Assert.Equal(unitA.Name, result.Value.UnitName);
		Assert.Single(harness.Timeline.PaidInstallmentIds);
		Assert.Single(harness.OutboxWriter.Entries);
	}

	[Fact]
	public async Task Handle_ST12_ST13_OverdueInstallmentInUnitAAfterTransferToB_SettlesPreservingUnitAAndSnapshot()
	{
		var utcNow = new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 8, 20);

		var unitA = new AcademyUnit("UNIT-A", "Unidade Origem A", "11222333000181");
		var unitB = new AcademyUnit("UNIT-B", "Unidade Destino B", "22333444000192");

		var member = CreateEligibleMember(unitA.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Semestral", 200m, 0m, 6, 5);
		var enrollment = new Enrollment(member.Id, plan.Id, unitA.Id, todayLocal.AddMonths(-1), todayLocal.AddMonths(5), 200m);

		var overdueInUnitA = new Installment(enrollment.Id, unitA.Id, 1, todayLocal.AddDays(-5), 200m);
		overdueInUnitA.MarkAsOverdue(todayLocal, utcNow.UtcDateTime);
		SetEnrollmentNavigation(overdueInUnitA, enrollment);

		member.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);
		enrollment.ChangeHomeUnit(unitB.Id, utcNow.UtcDateTime);

		var harness = new TestHarness(utcNow);
		harness.Installments.Seed(overdueInUnitA);
		harness.InstallmentReads.Seed(BuildDetailDto(overdueInUnitA, enrollment, member, plan, unitA));

		var handler = harness.CreateHandler();
		var result = await handler.Handle(
			new SettleInstallmentCommand(overdueInUnitA.Id, EPaymentMethod.Pix, "key-st12"),
			CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(unitA.Id, overdueInUnitA.UnitId);
		Assert.Equal(EInstallmentStatus.Paid, overdueInUnitA.Status);
		Assert.Equal(utcNow.UtcDateTime, overdueInUnitA.PaymentDate);

		Assert.Equal(unitA.Id, result.Value!.UnitId);
		Assert.Equal(unitA.Name, result.Value.UnitName);
		Assert.Equal(EInstallmentStatus.Paid, result.Value.Status);
		Assert.Equal(EPaymentMethod.Pix, result.Value.PaymentMethod);

		var outbox = Assert.Single(harness.OutboxWriter.Entries);
		Assert.Equal(member.Id, outbox.MemberId);
		Assert.Equal(overdueInUnitA.Id, outbox.InstallmentId);
	}

	[Fact]
	public async Task Handle_ST14_ST18_AlreadyPaidInstallment_ReturnsConflictWithoutSideEffectsOrReadQuery()
	{
		var utcNow = new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 8, 20);
		var unit = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);

		var paidInstallment = new Installment(enrollment.Id, unit.Id, 1, todayLocal, 150m);
		paidInstallment.Settle(EPaymentMethod.Pix, utcNow.UtcDateTime);
		SetEnrollmentNavigation(paidInstallment, enrollment);

		var harness = new TestHarness(utcNow);
		harness.Installments.Seed(paidInstallment);
		harness.InstallmentReads.Seed(BuildDetailDto(paidInstallment, enrollment, member, plan, unit));

		var handler = harness.CreateHandler();
		var result = await handler.Handle(
			new SettleInstallmentCommand(paidInstallment.Id, EPaymentMethod.Pix, "key-st14"),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("payment_conflict", result.Error!.Code);
		Assert.Equal("Apenas parcelas pendentes ou vencidas podem ser liquidadas.", result.Error.Message);
		Assert.Empty(harness.Timeline.PaidInstallmentIds);
		Assert.Empty(harness.OutboxWriter.Entries);
		Assert.Equal(0, harness.InstallmentReads.GetDetailCalls);
	}

	[Fact]
	public async Task Handle_ST15_ST18_CanceledInstallment_ReturnsConflictWithoutSideEffects()
	{
		var utcNow = new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 8, 20);
		var unit = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);

		var canceledInstallment = new Installment(enrollment.Id, unit.Id, 1, todayLocal, 150m);
		canceledInstallment.Cancel();
		SetEnrollmentNavigation(canceledInstallment, enrollment);

		var harness = new TestHarness(utcNow);
		harness.Installments.Seed(canceledInstallment);

		var handler = harness.CreateHandler();
		var result = await handler.Handle(
			new SettleInstallmentCommand(canceledInstallment.Id, EPaymentMethod.Pix, "key-st15"),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("payment_conflict", result.Error!.Code);
		Assert.Equal("Apenas parcelas pendentes ou vencidas podem ser liquidadas.", result.Error.Message);
		Assert.Empty(harness.Timeline.PaidInstallmentIds);
		Assert.Empty(harness.OutboxWriter.Entries);
	}

	[Theory]
	[InlineData(EEnrollmentStatus.Canceled)]
	[InlineData(EEnrollmentStatus.Closed)]
	public async Task Handle_ST16_ST17_RegularInstallmentOnInactiveEnrollment_ReturnsConflictWithoutSideEffects(
		EEnrollmentStatus enrollmentStatus)
	{
		var utcNow = new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.Zero);
		var todayLocal = new DateOnly(2026, 8, 20);
		var unit = new AcademyUnit("UNIT-A", "Unidade A", "11222333000181");
		var member = CreateEligibleMember(unit.Id, utcNow.UtcDateTime);
		var plan = new Plan("Plano Mensal", 150m, 0m, 1, 3);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);

		if (enrollmentStatus == EEnrollmentStatus.Canceled)
			enrollment.Cancel();
		else
			enrollment.Close();

		var regularInstallment = new Installment(enrollment.Id, unit.Id, 1, todayLocal, 150m);
		SetEnrollmentNavigation(regularInstallment, enrollment);

		var harness = new TestHarness(utcNow);
		harness.Installments.Seed(regularInstallment);

		var handler = harness.CreateHandler();
		var result = await handler.Handle(
			new SettleInstallmentCommand(regularInstallment.Id, EPaymentMethod.DebitCard, "key-st16-17"),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("payment_conflict", result.Error!.Code);
		Assert.Empty(harness.Timeline.PaidInstallmentIds);
		Assert.Empty(harness.OutboxWriter.Entries);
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

	private static void SetEnrollmentNavigation(Installment installment, Enrollment enrollment)
	{
		typeof(Installment)
			.GetProperty(nameof(Installment.Enrollment), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
			.SetValue(installment, enrollment);
	}

	private static InstallmentDetailDto BuildDetailDto(
		Installment installment,
		Enrollment enrollment,
		Member member,
		Plan plan,
		AcademyUnit unit) => new(
		Id: installment.Id,
		EnrollmentId: enrollment.Id,
		MemberId: member.Id,
		MemberName: member.Name,
		PlanId: plan.Id,
		PlanName: plan.Name,
		UnitId: unit.Id,
		UnitName: unit.Name,
		InstallmentNumber: installment.InstallmentNumber,
		DueDate: installment.DueDate,
		Amount: installment.Amount,
		IsCancellationFee: installment.IsCancellationFee,
		PaymentDate: installment.PaymentDate,
		PaymentMethod: installment.PaymentMethod,
		Status: installment.Status);

	private sealed class TestHarness(DateTimeOffset fixedUtcNow)
	{
		public FakeTimeProvider TimeProvider { get; } = new(fixedUtcNow);
		public FakeInstallmentRepository Installments { get; } = new();
		public FakeInstallmentReadRepository InstallmentReads { get; } = new();
		public FakeIdempotencyService Idempotency { get; } = new();
		public FakeTimelineService Timeline { get; } = new();
		public FakePaymentOutboxWriter OutboxWriter { get; } = new();

		public SettleInstallmentHandler CreateHandler() => new(
			Installments,
			InstallmentReads,
			new EnrollmentDomainService(),
			Idempotency,
			Timeline,
			OutboxWriter,
			TimeProvider);
	}

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}

	private sealed class FakeIdempotencyService : IIdempotencyService
	{
		public Task<Result> ExecuteAsync(string key, string requestFingerprint, Func<CancellationToken, Task<Result>> operation, CancellationToken cancellationToken = default)
			=> operation(cancellationToken);

		public Task<Result<T>> ExecuteAsync<T>(string key, string requestFingerprint, Func<CancellationToken, Task<Result<T>>> operation, CancellationToken cancellationToken = default)
			=> operation(cancellationToken);
	}

	private sealed class FakePaymentOutboxWriter : IPaymentOutboxWriter
	{
		public List<(Guid MemberId, Guid InstallmentId)> Entries { get; } = [];

		public void AddPaymentNotification(Guid memberId, Guid installmentId)
			=> Entries.Add((memberId, installmentId));
	}

	private sealed class FakeInstallmentRepository : IInstallmentRepository
	{
		private readonly Dictionary<Guid, Installment> _items = [];
		public void Seed(Installment installment) => _items[installment.Id] = installment;
		public void Add(Installment entity) => _items[entity.Id] = entity;
		public void Update(Installment entity) => _items[entity.Id] = entity;
		public Task<Installment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<Installment?> GetWithEnrollmentAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<IReadOnlyList<Installment>> PendingAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Installment>>(_items.Values.Where(i => i.Status == EInstallmentStatus.Pending).ToList());
		public Task<IReadOnlyList<Installment>> GetPendingCandidatesForOverdueAsync(DateOnly maxCandidateLocalDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Installment>>([]);
	}

	private sealed class FakeInstallmentReadRepository : IInstallmentReadRepository
	{
		private readonly Dictionary<Guid, InstallmentDetailDto> _details = [];
		public int GetDetailCalls { get; private set; }

		public void Seed(InstallmentDetailDto detail) => _details[detail.Id] = detail;

		public Task<InstallmentDetailDto?> GetDetailByIdAsync(Guid id, CancellationToken cancellationToken = default)
		{
			GetDetailCalls++;
			return Task.FromResult(_details.GetValueOrDefault(id));
		}

		public Task<PagedResult<InstallmentDetailDto>> ListAsync(int page, int pageSize, Guid? enrollmentId, Guid? memberId, Guid? unitId, EInstallmentStatus? status, DateOnly? dueDateFrom, DateOnly? dueDateTo, CancellationToken cancellationToken = default)
			=> Task.FromResult(new PagedResult<InstallmentDetailDto>([], page, pageSize, 0));
	}

	private sealed class FakeTimelineService : ITimelineService
	{
		public List<Guid> PaidInstallmentIds { get; } = [];

		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken)
		{
			PaidInstallmentIds.Add(installmentId);
			return Task.CompletedTask;
		}

		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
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
}