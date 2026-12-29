using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;

namespace TraininApp.Domain.Interfaces;

public interface IMemberTransferDomainService
{
	MemberTransferResult TransferHomeUnit(
		Member member,
		AcademyUnit currentUnit,
		AcademyUnit targetUnit,
		Enrollment? currentEnrollment,
		DateTime utcNow);
}
