using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Interfaces;

public interface IEnrollmentDomainService
{
	Enrollment CreateEnrollment(Member member, Plan plan, AcademyUnit unit, DateOnly startDate, bool hasOngoingEnrollment, DateOnly today);
	SwitchPlanResult SwitchPlan(Enrollment currentEnrollment, Member member, Plan newPlan, AcademyUnit unit, DateOnly startDate, DateOnly todayLocal, bool waiveEnrollmentFee = true);
	void FreezeEnrollment(Enrollment enrollment, DateOnly frozenAt);
	void UnfreezeEnrollment(Enrollment enrollment, DateOnly todayLocal);
	void CancelEnrollment(Enrollment enrollment, Plan plan, DateOnly todayLocal);
	void SettleInstallment(Installment installment, EPaymentMethod paymentMethod);
	void SettleInstallment(Installment installment, EPaymentMethod paymentMethod, DateTime paidAtUtc);

}
