using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Domain.Services;

public sealed class EnrollmentDomainService : IEnrollmentDomainService
{
	public Enrollment GenerateNewEnrollment(Member member, Plan plan, DateOnly startDate)
	{
		if (!member.Active || !plan.Active) throw new DomainException("Member and plan must be active.");
		var enrollment = new Enrollment(member.Id, plan.Id, startDate, startDate.AddMonths(plan.DurationMonths), plan.MonthlyBaseAmount);
		for (var i = 1; i <= plan.DurationMonths; i++) enrollment.Installments.Add(new Installment(enrollment.Id, i, startDate.AddMonths(i - 1), plan.MonthlyBaseAmount + (i == 1 ? plan.EnrollmentFee : 0)));
		return enrollment;
	}

	public Enrollment SwitchPlan(Enrollment currentEnrollment, Plan newPlan, DateOnly startDate)
	{
		currentEnrollment.Close();
		foreach (var installment in currentEnrollment.Installments.Where(x => x.Status == EInstallmentStatus.Pending)) installment.Cancel();
		return new Enrollment(currentEnrollment.MemberId, newPlan.Id, startDate, startDate.AddMonths(newPlan.DurationMonths), newPlan.MonthlyBaseAmount);
	}

	public void CancelEnrollment(Enrollment enrollment)
	{
		enrollment.Cancel();
		foreach (var installment in enrollment.Installments) installment.Cancel();
	}

	public void SettleInstallment(Installment installment, EPaymentMethod paymentMethod) => installment.Settle(paymentMethod);

	public Enrollment CreateEnrollment(
		Member member,
		Plan plan,
		AcademyUnit unit,
		DateOnly startDate,
		bool hasOngoingEnrollment,
		DateOnly today)
	{
		if (!member.Active)
			throw new DomainException("Não é possível criar matrícula para um membro inativo.");

		if (!plan.Active)
			throw new DomainException("Não é possível contratar um plano inativo.");

		if (!unit.Active)
			throw new DomainException("Não é possível vincular a matrícula a uma unidade inativa.");

		if (hasOngoingEnrollment)
			throw new DomainException("O membro já possui uma matrícula ativa ou trancada.");

		if (!member.ParQSigned)
			throw new DomainException("O membro precisa assinar o questionário PAR-Q antes de contratar um plano.");

		if (IsMinor(member.BirthDate, today) &&
			(string.IsNullOrWhiteSpace(member.GuardianName) || string.IsNullOrWhiteSpace(member.GuardianTaxId)))
		{
			throw new DomainException("Membros menores de 18 anos precisam de um responsável legal cadastrado antes da matrícula.");
		}

		var endDate = startDate.AddMonths(plan.DurationMonths);
		var enrollment = new Enrollment(
			memberId: member.Id,
			planId: plan.Id,
			homeUnitId: unit.Id,
			startDate: startDate,
			endDate: endDate,
			agreedMonthlyAmount: plan.MonthlyBaseAmount);

		for (var number = 1; number <= plan.DurationMonths; number++)
		{
			var dueDate = startDate.AddMonths(number - 1);
			var amount = number == 1
				? plan.MonthlyBaseAmount + plan.EnrollmentFee
				: plan.MonthlyBaseAmount;

			enrollment.Installments.Add(new Installment(
				enrollmentId: enrollment.Id,
				unitId: unit.Id,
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

