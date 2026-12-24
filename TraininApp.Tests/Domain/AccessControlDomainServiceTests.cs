using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using Xunit;

namespace TraininApp.Tests.Domain;


public sealed class AccessControlDomainServiceTests
{
	private readonly AccessControlDomainService service = new();

	// Fuso America/Sao_Paulo = UTC-3.
	// 2026-05-10T15:00:00Z -> 2026-05-10 12:00:00 local (2026-05-10).
	private static readonly DateTimeOffset ReferenceUtc = new(2026, 5, 10, 15, 0, 0, TimeSpan.Zero);
	private static readonly DateOnly ReferenceLocalDate = new(2026, 5, 10);

	[Fact]
	public void EvaluateAndCreateCheckIn_FirstDayOfEnrollmentValidity_PermitsAccess()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate, endDate: ReferenceLocalDate.AddDays(30));

		var checkIn = service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);

		Assert.Equal(unit.Id, checkIn.UnitId);
		Assert.Equal(member.Id, checkIn.MemberId);
		Assert.Equal(enrollment.Id, checkIn.EnrollmentId);
		Assert.Equal(ReferenceLocalDate, checkIn.LocalDate);
		Assert.Equal(ReferenceUtc, checkIn.CheckedInAtUtc);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_LastDayOfEnrollmentValidity_PermitsAccess()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-30), endDate: ReferenceLocalDate);

		var checkIn = service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);

		Assert.Equal(ReferenceLocalDate, checkIn.LocalDate);
		Assert.Equal(enrollment.Id, checkIn.EnrollmentId);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_FutureEnrollment_ThrowsDomainException()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(1), endDate: ReferenceLocalDate.AddDays(31));

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);
		});
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_ExpiredEnrollmentEvenWithActiveStatus_ThrowsDomainException()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-31), endDate: ReferenceLocalDate.AddDays(-1));

		Assert.Equal(EEnrollmentStatus.Active, enrollment.Status);

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);
		});
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_InactiveMember_ThrowsDomainException()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		member.Deactivate(ReferenceUtc.UtcDateTime);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-5), endDate: ReferenceLocalDate.AddDays(25));

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);
		});
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_InactiveUnit_ThrowsDomainException()
	{
		var unit = CreateUnit();
		unit.Deactivate(ReferenceUtc.UtcDateTime);
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-5), endDate: ReferenceLocalDate.AddDays(25));

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);
		});
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_OverdueInstallmentWithZeroGracePeriod_ThrowsDomainException()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-10), endDate: ReferenceLocalDate.AddDays(20));
		enrollment.Installments.Add(new Installment(enrollment.Id, unit.Id, 1, dueDate: ReferenceLocalDate.AddDays(-1), amount: 150m));

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);
		});
	}

		[Fact]
	public void EvaluateAndCreateCheckIn_InstallmentDueTodayWithZeroGracePeriod_PermitsAccess()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-10), endDate: ReferenceLocalDate.AddDays(20));
		enrollment.Installments.Add(new Installment(enrollment.Id, unit.Id, 1, dueDate: ReferenceLocalDate, amount: 150m));

		var checkIn = service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc, gracePeriodDays: 0);

		Assert.Equal(member.Id, checkIn.MemberId);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_InstallmentAtExactGracePeriodBoundary_PermitsAccess()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-10), endDate: ReferenceLocalDate.AddDays(20));
		enrollment.Installments.Add(new Installment(enrollment.Id, unit.Id, 1, dueDate: ReferenceLocalDate.AddDays(-3), amount: 150m));

		var checkIn = service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc, gracePeriodDays: 3);

		Assert.Equal(member.Id, checkIn.MemberId);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_PaidOrCanceledPastDueInstallments_PermitsAccess()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-40), endDate: ReferenceLocalDate.AddDays(20));

		var paid = new Installment(enrollment.Id, unit.Id, 1, dueDate: ReferenceLocalDate.AddDays(-30), amount: 150m);
		paid.Settle(EPaymentMethod.Pix, ReferenceUtc.AddDays(-30).UtcDateTime);

		var canceled = new Installment(enrollment.Id, unit.Id, 2, dueDate: ReferenceLocalDate.AddDays(-15), amount: 150m);
		canceled.Cancel();

		enrollment.Installments.Add(paid);
		enrollment.Installments.Add(canceled);

		var checkIn = service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc, gracePeriodDays: 0);

		Assert.Equal(member.Id, checkIn.MemberId);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_SingleUnitPlanAtHomeUnit_PermitsAccess()
	{
		var homeUnit = CreateUnit("UNIT-A");
		var member = CreateMember(homeUnit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, homeUnit.Id, startDate: ReferenceLocalDate.AddDays(-5), endDate: ReferenceLocalDate.AddDays(25));

		var checkIn = service.EvaluateAndCreateCheckIn(homeUnit, member, enrollment, plan, ReferenceUtc);

		Assert.Equal(homeUnit.Id, checkIn.UnitId);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_SingleUnitPlanAtDifferentUnit_ThrowsDomainException()
	{
		var homeUnit = CreateUnit("UNIT-A");
		var otherUnit = CreateUnit("UNIT-B");
		var member = CreateMember(homeUnit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, homeUnit.Id, startDate: ReferenceLocalDate.AddDays(-5), endDate: ReferenceLocalDate.AddDays(25));

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(otherUnit, member, enrollment, plan, ReferenceUtc);
		});
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_NetworkPlanAtDifferentUnit_PermitsAccess()
	{
		var homeUnit = CreateUnit("UNIT-A");
		var branchUnit = CreateUnit("UNIT-B");
		var member = CreateMember(homeUnit.Id);
		var plan = CreatePlan(EPlanAccessScope.Network);
		var enrollment = CreateEnrollment(member.Id, plan.Id, homeUnit.Id, startDate: ReferenceLocalDate.AddDays(-5), endDate: ReferenceLocalDate.AddDays(25));

		var checkIn = service.EvaluateAndCreateCheckIn(branchUnit, member, enrollment, plan, ReferenceUtc);

		Assert.Equal(branchUnit.Id, checkIn.UnitId);
		Assert.Equal(homeUnit.Id, enrollment.HomeUnitId);
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_UnknownPlanAccessScopeEnumValue_ThrowsDomainException()
	{
		var unit = CreateUnit();
		var member = CreateMember(unit.Id);
		var invalidScope = (EPlanAccessScope)999;
		var plan = CreatePlan(invalidScope);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: ReferenceLocalDate.AddDays(-5), endDate: ReferenceLocalDate.AddDays(25));

		Assert.Throws<DomainException>(() =>
		{
			service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, ReferenceUtc);
		});
	}

	[Fact]
	public void EvaluateAndCreateCheckIn_UnitTimeZoneCrossingMidnight_ComputesLocalDateFromUnitTimeZone()
	{
		// 2026-05-11T01:30:00Z -> Em America/Sao_Paulo (UTC-3) ainda é 2026-05-10 22:30:00.
		var lateNightUtc = new DateTimeOffset(2026, 5, 11, 1, 30, 0, TimeSpan.Zero);
		var unit = CreateUnit("UNIT-SP", "America/Sao_Paulo");
		var member = CreateMember(unit.Id);
		var plan = CreatePlan(EPlanAccessScope.SingleUnit);
		var enrollment = CreateEnrollment(member.Id, plan.Id, unit.Id, startDate: new DateOnly(2026, 5, 1), endDate: new DateOnly(2026, 5, 10));

		var checkIn = service.EvaluateAndCreateCheckIn(unit, member, enrollment, plan, lateNightUtc);

		Assert.Equal(new DateOnly(2026, 5, 10), checkIn.LocalDate);
	}

	private static AcademyUnit CreateUnit(string code = "UNIT-HQ", string timeZoneId = AcademyUnit.DefaultTimeZoneId)
		=> new(code, $"Unidade {code}", $"123456780001{Random.Shared.Next(10, 99)}", timeZoneId);
	private static Member CreateMember(Guid homeUnitId)
	{
		var member = new Member(Guid.CreateVersion7(), "João da Silva", $"987654321{Random.Shared.Next(10, 99)}", new DateOnly(1995, 5, 10), homeUnitId: homeUnitId);
		member.SignParQ(DateTime.UtcNow);
		return member;
	}
	private static Plan CreatePlan(EPlanAccessScope accessScope)
	=> new($"Plano {accessScope}", monthlyBaseAmount: 200m, enrollmentFee: 0m, durationMonths: 1, daysPerWeek: 5, accessScope: accessScope);
	private static Enrollment CreateEnrollment(Guid memberId, Guid planId, Guid homeUnitId, DateOnly startDate, DateOnly endDate)
	=> new(memberId, planId, homeUnitId, startDate, endDate, agreedMonthlyAmount: 200m);
}