using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Reports;

public sealed record UnitOverdueInstallmentResponse(
	Guid InstallmentId,
	Guid EnrollmentId,
	Guid MemberId,
	string MemberName,
	int InstallmentNumber,
	DateOnly DueDate,
	int DaysOverdue,
	decimal Amount,
	bool IsCancellationFee);
