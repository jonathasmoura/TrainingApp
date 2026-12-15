using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record InstallmentResponse(
	Guid Id,
	Guid UnitId,
	int InstallmentNumber,
	DateOnly DueDate,
	decimal Amount,
	bool IsCancellationFee,
	DateTime? PaymentDate,
	EPaymentMethod? PaymentMethod,
	EInstallmentStatus Status);