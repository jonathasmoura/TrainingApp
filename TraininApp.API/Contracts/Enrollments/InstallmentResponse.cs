using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record InstallmentResponse(
	Guid Id,
	Guid UnitId,
	int InstallmentNumber,
	DateOnly DueDate,
	decimal Amount,
	DateTime? PaymentDate,
	EPaymentMethod? PaymentMethod,
	EInstallmentStatus Status);