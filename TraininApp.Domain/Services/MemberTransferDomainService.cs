using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Domain.Services;

public sealed class MemberTransferDomainService : IMemberTransferDomainService
{
	public MemberTransferResult TransferHomeUnit(
		Member member,
		AcademyUnit currentUnit,
		AcademyUnit targetUnit,
		Enrollment? currentEnrollment,
		DateTime utcNow)
	{
		ArgumentNullException.ThrowIfNull(member);
		ArgumentNullException.ThrowIfNull(currentUnit);
		ArgumentNullException.ThrowIfNull(targetUnit);

		if (!member.Active)
			throw new DomainException("Não é possível transferir um membro inativo.");

		if (member.HomeUnitId != currentUnit.Id)
			throw new DomainException("A unidade de origem informada não corresponde à unidade atual do membro.");

		if (!targetUnit.Active)
			throw new DomainException("Não é possível transferir o membro para uma unidade inativa.");

		if (currentEnrollment is not null)
		{
			if (currentEnrollment.MemberId != member.Id)
				throw new DomainException("A matrícula informada não pertence ao membro.");

			if (currentEnrollment.Status is not (EEnrollmentStatus.Active or EEnrollmentStatus.Pending))
				throw new DomainException("Apenas matrículas ativas ou pendentes permitem transferência de unidade de origem.");

			var todayLocal = currentUnit.GetLocalDate(new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)));

			var hasDelinquency = currentEnrollment.Installments.Any(installment =>
				installment.Status == EInstallmentStatus.Overdue ||
				(installment.Status == EInstallmentStatus.Pending && installment.DueDate < todayLocal));

			if (hasDelinquency)
				throw new DomainException("Não é possível transferir o membro enquanto houver parcelas vencidas ou em atraso.");
		}

		var previousUnitId = member.HomeUnitId;

		if (previousUnitId == targetUnit.Id &&
			(currentEnrollment is null || currentEnrollment.HomeUnitId == targetUnit.Id))
		{
			return new MemberTransferResult(
				Changed: false,
				PreviousHomeUnitId: previousUnitId,
				NewHomeUnitId: targetUnit.Id,
				EnrollmentUpdated: false);
		}

		var memberChanged = member.ChangeHomeUnit(targetUnit.Id, utcNow);
		var enrollmentChanged = currentEnrollment is not null && currentEnrollment.ChangeHomeUnit(targetUnit.Id, utcNow);

		return new MemberTransferResult(
			Changed: memberChanged || enrollmentChanged,
			PreviousHomeUnitId: previousUnitId,
			NewHomeUnitId: targetUnit.Id,
			EnrollmentUpdated: enrollmentChanged);
	}
}

