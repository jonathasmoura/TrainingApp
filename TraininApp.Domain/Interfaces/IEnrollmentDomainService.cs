using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Interfaces;

public interface IEnrollmentDomainService
{
	Enrollment GenerateNewEnrollment(Member member, Plan plan, DateOnly startDate);
	Enrollment CreateEnrollment(Member member, Plan plan, AcademyUnit unit, DateOnly startDate, bool hasOngoingEnrollment, DateOnly today);
	Enrollment SwitchPlan(Enrollment currentEnrollment, Plan newPlan, DateOnly startDate);
	void CancelEnrollment(Enrollment enrollment);
	void SettleInstallment(Installment installment, EPaymentMethod paymentMethod);
}
