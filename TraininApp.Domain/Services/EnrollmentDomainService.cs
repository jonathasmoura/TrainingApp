using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Domain.Services;

public sealed class EnrollmentDomainService : IEnrollmentDomainService
{
	public Enrollment CreateEnrollment(
		Member member,
		Plan plan,
		AcademyUnit unit,
		DateOnly startDate,
		bool hasOngoingEnrollment,
		DateOnly today)
	{
		ValidateEligibility(member, plan, unit, today);

		if (hasOngoingEnrollment)
			throw new DomainException("O membro já possui uma matrícula ativa ou trancada.");

		return BuildEnrollmentWithInstallments(member.Id, plan, unit.Id, startDate, includeEnrollmentFee: true);
	}

	public SwitchPlanResult SwitchPlan(
		Enrollment currentEnrollment,
		Member member,
		Plan newPlan,
		AcademyUnit unit,
		DateOnly startDate,
		DateOnly todayLocal,
		bool waiveEnrollmentFee = true)
	{
		if (currentEnrollment.Status != EEnrollmentStatus.Active)
			throw new DomainException("Apenas matrículas ativas permitem troca de plano.");

		if (currentEnrollment.PlanId == newPlan.Id)
			throw new DomainException("O novo plano deve ser diferente do plano atual.");

		if (startDate < todayLocal)
			throw new DomainException("A data de início do novo plano não pode ser anterior à data atual da unidade.");

		ValidateEligibility(member, newPlan, unit, todayLocal);

		currentEnrollment.Close();

		foreach (var installment in currentEnrollment.Installments.Where(i => i.Status == EInstallmentStatus.Pending))
		{
			installment.Cancel();
		}

		var newEnrollment = BuildEnrollmentWithInstallments(
			member.Id,
			newPlan,
			unit.Id,
			startDate,
			includeEnrollmentFee: !waiveEnrollmentFee);

		return new SwitchPlanResult(currentEnrollment, newEnrollment);
	}

	public void FreezeEnrollment(Enrollment enrollment, DateOnly frozenAt)
		=> enrollment.Freeze(frozenAt);

	public void UnfreezeEnrollment(Enrollment enrollment, DateOnly todayLocal)
		=> enrollment.Unfreeze(todayLocal);

	public void CancelEnrollment(Enrollment enrollment, Plan plan, DateOnly todayLocal)
	{
		if (enrollment.Status is not (EEnrollmentStatus.Active or EEnrollmentStatus.Frozen))
			throw new DomainException("Apenas matrículas ativas ou trancadas podem ser canceladas.");

		var pendingInstallments = enrollment.Installments
			.Where(i => i.Status == EInstallmentStatus.Pending)
			.ToList();

		var cancellationFeeAmount = CalculateCancellationFee(plan, enrollment.StartDate, todayLocal, pendingInstallments);

		foreach (var installment in pendingInstallments)
		{
			installment.Cancel();
		}

		if (cancellationFeeAmount > 0m)
		{
			var nextNumber = enrollment.Installments.Count == 0
				? 1
				: enrollment.Installments.Max(i => i.InstallmentNumber) + 1;

			enrollment.Installments.Add(Installment.CreateCancellationFee(
				enrollmentId: enrollment.Id,
				unitId: enrollment.HomeUnitId,
				installmentNumber: nextNumber,
				dueDate: todayLocal,
				amount: cancellationFeeAmount));
		}

		enrollment.Cancel();
	}

	public void SettleInstallment(Installment installment, EPaymentMethod paymentMethod)
		=> installment.Settle(paymentMethod, DateTime.UtcNow);

	public void SettleInstallment(Installment installment, EPaymentMethod paymentMethod, DateTime paidAtUtc)
		=> installment.Settle(paymentMethod, paidAtUtc);

	private static decimal CalculateCancellationFee(
		Plan plan,
		DateOnly enrollmentStartDate,
		DateOnly todayLocal,
		IReadOnlyCollection<Installment> pendingInstallments)
	{
		if (plan.LockInMonths <= 0 || plan.CancellationFeePercentage <= 0m)
			return 0m;

		var lockInEndDate = enrollmentStartDate.AddMonths(plan.LockInMonths);
		if (todayLocal >= lockInEndDate)
			return 0m;

		var remainingBalance = pendingInstallments.Sum(i => i.Amount);
		if (remainingBalance <= 0m)
			return 0m;

		return Math.Round(
			remainingBalance * (plan.CancellationFeePercentage / 100m),
			2,
			MidpointRounding.AwayFromZero);
	}

	private static void ValidateEligibility(Member member, Plan plan, AcademyUnit unit, DateOnly today)
	{
		if (!member.Active)
			throw new DomainException("Não é possível criar matrícula para um membro inativo.");

		if (!plan.Active)
			throw new DomainException("Não é possível contratar um plano inativo.");

		if (!unit.Active)
			throw new DomainException("Não é possível vincular a matrícula a uma unidade inativa.");

		if (!member.IsParQValid(today))
			throw new ParQInvalidOrExpiredException("O questionário PAR-Q do membro precisa estar assinado e dentro da validade anual antes de contratar um plano.");

		if (IsMinor(member.BirthDate, today) &&
			(string.IsNullOrWhiteSpace(member.GuardianName) || string.IsNullOrWhiteSpace(member.GuardianTaxId)))
		{
			throw new DomainException("Membros menores de 18 anos precisam de um responsável legal cadastrado antes da matrícula.");
		}
	}

	private static Enrollment BuildEnrollmentWithInstallments(
		Guid memberId,
		Plan plan,
		Guid unitId,
		DateOnly startDate,
		bool includeEnrollmentFee)
	{
		var endDate = startDate.AddMonths(plan.DurationMonths);
		var enrollment = new Enrollment(
			memberId: memberId,
			planId: plan.Id,
			homeUnitId: unitId,
			startDate: startDate,
			endDate: endDate,
			agreedMonthlyAmount: plan.MonthlyBaseAmount);

		for (var number = 1; number <= plan.DurationMonths; number++)
		{
			var dueDate = startDate.AddMonths(number - 1);
			var amount = number == 1 && includeEnrollmentFee
				? plan.MonthlyBaseAmount + plan.EnrollmentFee
				: plan.MonthlyBaseAmount;

			enrollment.Installments.Add(new Installment(
				enrollmentId: enrollment.Id,
				unitId: unitId,
				installmentNumber: number,
				dueDate: dueDate,
				amount: amount));
		}

		return enrollment;
	}

	private static bool IsMinor(DateOnly birthDate, DateOnly referenceDate)
	{
		var age = referenceDate.Year - birthDate.Year;
		if (birthDate > referenceDate.AddYears(-age))
			age--;

		return age < 18;
	}
}

