using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Domain.Services;

public sealed class AccessControlDomainService : IAccessControlDomainService
{
	public UnitCheckIn EvaluateAndCreateCheckIn(
		AcademyUnit unit,
		Member member,
		Enrollment enrollment,
		Plan plan,
		DateTimeOffset utcNow,
		int gracePeriodDays = 0,
		Guid? authorizedByUserId = null,
		int activeCheckInsInWindowCount = 0)
	{
		ArgumentNullException.ThrowIfNull(unit);
		ArgumentNullException.ThrowIfNull(member);
		ArgumentNullException.ThrowIfNull(enrollment);
		ArgumentNullException.ThrowIfNull(plan);

		if (gracePeriodDays < 0)
			throw new DomainException("Os dias de carência não podem ser negativos.");

		if (activeCheckInsInWindowCount < 0)
			throw new DomainException("A contagem de check-ins ativos na janela não pode ser negativa.");

		if (!unit.Active)
			throw new DomainException("A unidade informada está inativa e não permite check-in.");

		if (!unit.IsOpenAt(utcNow))
			throw new UnitOperationalGovernanceException(
				"unit_closed",
				$"A unidade '{unit.Name}' está fechada no horário local atual ({unit.GetLocalTime(utcNow):HH:mm}).");

		if (unit.MaxSimultaneousCapacity.HasValue && activeCheckInsInWindowCount >= unit.MaxSimultaneousCapacity.Value)
			throw new UnitOperationalGovernanceException(
				"unit_capacity_exceeded",
				$"A unidade '{unit.Name}' atingiu sua capacidade máxima simultânea ({unit.MaxSimultaneousCapacity.Value} alunos).");

		if (!member.Active)
			throw new DomainException("O membro está inativo e não possui permissão de acesso.");

		if (enrollment.MemberId != member.Id)
			throw new DomainException("A matrícula informada não pertence ao membro.");

		if (enrollment.PlanId != plan.Id)
			throw new DomainException("O plano informado não corresponde ao plano da matrícula.");

		if (enrollment.Status != EEnrollmentStatus.Active)
			throw new DomainException("Apenas matrículas ativas permitem check-in.");

		var todayLocal = unit.GetLocalDate(utcNow);

		if (!member.IsParQValid(todayLocal))
			throw new ParQInvalidOrExpiredException("O questionário PAR-Q do membro está pendente ou vencido e precisa ser renovado antes do check-in.");

		if (todayLocal < enrollment.StartDate)
			throw new DomainException("A matrícula ainda não iniciou sua vigência.");

		if (todayLocal > enrollment.EndDate)
			throw new DomainException("A matrícula está expirada.");

		ValidateAccessScope(unit, enrollment, plan);
		ValidateFinancialStanding(enrollment, todayLocal, gracePeriodDays);

		return new UnitCheckIn(
			unitId: unit.Id,
			memberId: member.Id,
			enrollmentId: enrollment.Id,
			checkedInAtUtc: utcNow,
			localDate: todayLocal,
			authorizedByUserId: authorizedByUserId);
	}

	private static void ValidateAccessScope(AcademyUnit unit, Enrollment enrollment, Plan plan)
	{
		switch (plan.AccessScope)
		{
			case EPlanAccessScope.SingleUnit:
				if (enrollment.HomeUnitId != unit.Id)
					throw new DomainException("O plano contratado permite acesso apenas na unidade de origem da matrícula.");
				break;

			case EPlanAccessScope.Network:
				break;

			default:
				throw new DomainException($"Escopo de acesso de plano não suportado: '{plan.AccessScope}'.");
		}
	}

	private static void ValidateFinancialStanding(Enrollment enrollment, DateOnly todayLocal, int gracePeriodDays)
	{
		var hasOverdueInstallment = enrollment.Installments.Any(installment =>
			installment.Status == EInstallmentStatus.Pending &&
			installment.DueDate.AddDays(gracePeriodDays) < todayLocal);

		if (hasOverdueInstallment)
			throw new DomainException("Check-in bloqueado devido à existência de parcela vencida.");
	}
}
