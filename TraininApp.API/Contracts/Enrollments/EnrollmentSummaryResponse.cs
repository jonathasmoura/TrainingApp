using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record EnrollmentSummaryResponse(
	Guid Id,
	Guid MemberId,
	string MemberName,
	Guid PlanId,
	string PlanName,
	Guid HomeUnitId,
	string HomeUnitName,
	DateOnly StartDate,
	DateOnly EndDate,
	decimal AgreedMonthlyAmount,
	EEnrollmentStatus Status,
	int TotalInstallments,
	int PaidInstallments);