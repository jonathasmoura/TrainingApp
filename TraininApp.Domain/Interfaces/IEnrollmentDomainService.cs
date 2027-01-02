using TraininApp.Domain.Entities;

namespace TraininApp.Domain.Interfaces;

public interface IAccessControlDomainService
{
	UnitCheckIn EvaluateAndCreateCheckIn(
		AcademyUnit unit,
		Member member,
		Enrollment enrollment,
		Plan plan,
		DateTimeOffset utcNow,
		int gracePeriodDays = 0,
		Guid? authorizedByUserId = null,
		int activeCheckInsInWindowCount = 0);
}
