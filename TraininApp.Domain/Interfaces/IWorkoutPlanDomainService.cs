using TraininApp.Domain.Entities;

namespace TraininApp.Domain.Interfaces;

public interface IWorkoutPlanDomainService
{
	void ValidatePrescription(Member member, Professional professional, DateOnly startDate);
}
