using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record EnrollmentSummaryDto(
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

