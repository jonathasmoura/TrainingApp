using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record UnitOverdueInstallmentDto(
	Guid InstallmentId,
	Guid EnrollmentId,
	Guid MemberId,
	string MemberName,
	int InstallmentNumber,
	DateOnly DueDate,
	int DaysOverdue,
	decimal Amount,
	bool IsCancellationFee);

