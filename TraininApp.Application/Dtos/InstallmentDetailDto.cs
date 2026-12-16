using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record InstallmentDetailDto(
	Guid Id,
	Guid EnrollmentId,
	Guid MemberId,
	string MemberName,
	Guid PlanId,
	string PlanName,
	Guid UnitId,
	string UnitName,
	int InstallmentNumber,
	DateOnly DueDate,
	decimal Amount,
	bool IsCancellationFee,
	DateTime? PaymentDate,
	EPaymentMethod? PaymentMethod,
	EInstallmentStatus Status);

