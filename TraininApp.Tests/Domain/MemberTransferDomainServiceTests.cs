using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Domain;


public sealed class MemberTransferDomainServiceTests
{
	private readonly MemberTransferDomainService service = new();

	// America/Sao_Paulo = UTC-3 -> 2026-06-15T15:00:00Z = 2026-06-15 12:00:00 local (2026-06-15).
	private static readonly DateTimeOffset ReferenceUtcOffset = new(2026, 6, 15, 15, 0, 0, TimeSpan.Zero);
	private static readonly DateTime ReferenceUtc = ReferenceUtcOffset.UtcDateTime;
	private static readonly DateOnly ReferenceLocalDate = new(2026, 6, 15);

	[Fact]
	public void TransferHomeUnit_MemberWithoutEnrollment_UpdatesMemberAndReturnsChangedTrue()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);

		var result = service.TransferHomeUnit(member, sourceUnit, targetUnit, currentEnrollment: null, ReferenceUtc);

		Assert.True(result.Changed);
		Assert.Equal(sourceUnit.Id, result.PreviousHomeUnitId);
		Assert.Equal(targetUnit.Id, result.NewHomeUnitId);
		Assert.False(result.EnrollmentUpdated);
		Assert.Equal(targetUnit.Id, member.HomeUnitId);
		Assert.Equal(ReferenceUtc, member.UpdatedAt);
	}

	[Fact]
	public void TransferHomeUnit_MemberWithActiveEnrollment_UpdatesMemberAndEnrollmentPreservingInstallments()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		var enrollment = CreateEnrollment(member.Id, sourceUnit.Id, EEnrollmentStatus.Active);

		var paidInstallment = new Installment(enrollment.Id, sourceUnit.Id, 1, ReferenceLocalDate.AddDays(-30), 250m);
		paidInstallment.Settle(EPaymentMethod.Pix, ReferenceUtc.AddDays(-30));
		var paidUpdatedAtBefore = paidInstallment.UpdatedAt;

		var canceledInstallment = new Installment(enrollment.Id, sourceUnit.Id, 2, ReferenceLocalDate.AddDays(-5), 250m);
		canceledInstallment.Cancel();
		var canceledUpdatedAtBefore = canceledInstallment.UpdatedAt;

		var futurePendingInstallment = new Installment(enrollment.Id, sourceUnit.Id, 3, ReferenceLocalDate.AddDays(15), 250m);
		var futureUpdatedAtBefore = futurePendingInstallment.UpdatedAt;

		enrollment.Installments.Add(paidInstallment);
		enrollment.Installments.Add(canceledInstallment);
		enrollment.Installments.Add(futurePendingInstallment);

		var result = service.TransferHomeUnit(member, sourceUnit, targetUnit, enrollment, ReferenceUtc);

		Assert.True(result.Changed);
		Assert.True(result.EnrollmentUpdated);
		Assert.Equal(targetUnit.Id, member.HomeUnitId);
		Assert.Equal(ReferenceUtc, member.UpdatedAt);
		Assert.Equal(targetUnit.Id, enrollment.HomeUnitId);
		Assert.Equal(ReferenceUtc, enrollment.UpdatedAt);

		// Parcelas históricas e futuras permanecem 100% intactas (UnitId original, Status, Amount, DueDate e UpdatedAt)
		Assert.Equal(EInstallmentStatus.Paid, paidInstallment.Status);
		Assert.Equal(sourceUnit.Id, paidInstallment.UnitId);
		Assert.Equal(paidUpdatedAtBefore, paidInstallment.UpdatedAt);

		Assert.Equal(EInstallmentStatus.Canceled, canceledInstallment.Status);
		Assert.Equal(sourceUnit.Id, canceledInstallment.UnitId);
		Assert.Equal(canceledUpdatedAtBefore, canceledInstallment.UpdatedAt);

		Assert.Equal(EInstallmentStatus.Pending, futurePendingInstallment.Status);
		Assert.Equal(sourceUnit.Id, futurePendingInstallment.UnitId);
		Assert.Equal(futureUpdatedAtBefore, futurePendingInstallment.UpdatedAt);
	}

	[Fact]
	public void TransferHomeUnit_MemberWithPendingEnrollment_UpdatesMemberAndEnrollment()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		var enrollment = CreateEnrollment(
			member.Id,
			sourceUnit.Id,
			EEnrollmentStatus.Pending,
			startDate: ReferenceLocalDate.AddDays(5),
			endDate: ReferenceLocalDate.AddDays(35));

		var result = service.TransferHomeUnit(member, sourceUnit, targetUnit, enrollment, ReferenceUtc);

		Assert.True(result.Changed);
		Assert.True(result.EnrollmentUpdated);
		Assert.Equal(targetUnit.Id, member.HomeUnitId);
		Assert.Equal(targetUnit.Id, enrollment.HomeUnitId);
	}

	[Fact]
	public void TransferHomeUnit_SameTargetUnitAsCurrent_IsIdempotentAndDoesNotMutateUpdatedAt()
	{
		var currentUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var member = CreateMember(currentUnit.Id);
		var enrollment = CreateEnrollment(member.Id, currentUnit.Id, EEnrollmentStatus.Active);

		var memberUpdatedAtBefore = member.UpdatedAt;
		var enrollmentUpdatedAtBefore = enrollment.UpdatedAt;

		var result = service.TransferHomeUnit(member, currentUnit, currentUnit, enrollment, ReferenceUtc);

		Assert.False(result.Changed);
		Assert.False(result.EnrollmentUpdated);
		Assert.Equal(currentUnit.Id, result.PreviousHomeUnitId);
		Assert.Equal(currentUnit.Id, result.NewHomeUnitId);
		Assert.Equal(memberUpdatedAtBefore, member.UpdatedAt);
		Assert.Equal(enrollmentUpdatedAtBefore, enrollment.UpdatedAt);
	}

	[Fact]
	public void TransferHomeUnit_TargetUnitInactive_ThrowsDomainException()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Inativa");
		targetUnit.Deactivate(ReferenceUtc);
		var member = CreateMember(sourceUnit.Id);

		Assert.Throws<DomainException>(() =>
		{
			_ = service.TransferHomeUnit(member, sourceUnit, targetUnit, currentEnrollment: null, ReferenceUtc);
		});
	}

	[Fact]
	public void TransferHomeUnit_InactiveMember_ThrowsDomainException()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		member.Deactivate(ReferenceUtc);

		Assert.Throws<DomainException>(() =>
		{
			_ = service.TransferHomeUnit(member, sourceUnit, targetUnit, currentEnrollment: null, ReferenceUtc);
		});
	}

	[Theory]
	[InlineData(EEnrollmentStatus.Frozen)]
	[InlineData(EEnrollmentStatus.Closed)]
	[InlineData(EEnrollmentStatus.Canceled)]
	public void TransferHomeUnit_IncompatibleEnrollmentStatus_ThrowsDomainException(EEnrollmentStatus status)
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		var enrollment = CreateEnrollment(member.Id, sourceUnit.Id, status);

		Assert.Throws<DomainException>(() =>
		{
			_ = service.TransferHomeUnit(member, sourceUnit, targetUnit, enrollment, ReferenceUtc);
		});
	}

	[Fact]
	public void TransferHomeUnit_EnrollmentWithOverdueInstallment_ThrowsDomainException()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		var enrollment = CreateEnrollment(member.Id, sourceUnit.Id, EEnrollmentStatus.Active);

		var overdueInstallment = new Installment(enrollment.Id, sourceUnit.Id, 1, ReferenceLocalDate.AddDays(-5), 250m);
		overdueInstallment.MarkAsOverdue(ReferenceLocalDate, ReferenceUtc);
		enrollment.Installments.Add(overdueInstallment);

		Assert.Throws<DomainException>(() =>
		{
			_ = service.TransferHomeUnit(member, sourceUnit, targetUnit, enrollment, ReferenceUtc);
		});
	}

	[Fact]
	public void TransferHomeUnit_EnrollmentWithPastDuePendingInstallment_ThrowsDomainException()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		var enrollment = CreateEnrollment(member.Id, sourceUnit.Id, EEnrollmentStatus.Active);

		var pastDuePendingInstallment = new Installment(enrollment.Id, sourceUnit.Id, 1, ReferenceLocalDate.AddDays(-1), 250m);
		enrollment.Installments.Add(pastDuePendingInstallment);

		Assert.Throws<DomainException>(() =>
		{
			_ = service.TransferHomeUnit(member, sourceUnit, targetUnit, enrollment, ReferenceUtc);
		});
	}

	[Fact]
	public void TransferHomeUnit_EnrollmentWithInstallmentDueToday_PermitsTransfer()
	{
		var sourceUnit = CreateUnit("UNIT-A", "Unidade Centro");
		var targetUnit = CreateUnit("UNIT-B", "Unidade Zona Sul");
		var member = CreateMember(sourceUnit.Id);
		var enrollment = CreateEnrollment(member.Id, sourceUnit.Id, EEnrollmentStatus.Active);

		var dueTodayInstallment = new Installment(enrollment.Id, sourceUnit.Id, 1, ReferenceLocalDate, 250m);
		enrollment.Installments.Add(dueTodayInstallment);

		var result = service.TransferHomeUnit(member, sourceUnit, targetUnit, enrollment, ReferenceUtc);

		Assert.True(result.Changed);
		Assert.Equal(targetUnit.Id, member.HomeUnitId);
		Assert.Equal(targetUnit.Id, enrollment.HomeUnitId);
	}

	private static AcademyUnit CreateUnit(string code, string name)
		=> new(code, name, "11222333000181", AcademyUnit.DefaultTimeZoneId);

	private static Member CreateMember(Guid homeUnitId)
		=> new(
			userId: Guid.CreateVersion7(),
			name: "Aluno Teste",
			taxId: "12345678901",
			birthDate: new DateOnly(1995, 5, 10),
			homeUnitId: homeUnitId);

	private static Enrollment CreateEnrollment(
		Guid memberId,
		Guid homeUnitId,
		EEnrollmentStatus status,
		DateOnly? startDate = null,
		DateOnly? endDate = null)
	{
		var start = startDate ?? ReferenceLocalDate.AddDays(-10);
		var end = endDate ?? ReferenceLocalDate.AddDays(20);
		var enrollment = new Enrollment(memberId, Guid.CreateVersion7(), homeUnitId, start, end, 250m);

		switch (status)
		{
			case EEnrollmentStatus.Active:
				break;
			case EEnrollmentStatus.Frozen:
				enrollment.Freeze(ReferenceLocalDate.AddDays(-2));
				break;
			case EEnrollmentStatus.Closed:
				enrollment.Close();
				break;
			case EEnrollmentStatus.Canceled:
				enrollment.Cancel();
				break;
			case EEnrollmentStatus.Pending:
				SetEnrollmentStatus(enrollment, EEnrollmentStatus.Pending);
				break;
		}
		return enrollment;
	}
	private static void SetEnrollmentStatus(Enrollment enrollment, EEnrollmentStatus status)
	{
		var prop = typeof(Enrollment).GetProperty(nameof(Enrollment.Status))!;
		prop.SetValue(enrollment, status);
	}
}