using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record InstallmentDto(
	Guid Id,
	Guid UnitId,
	int InstallmentNumber,
	DateOnly DueDate,
	decimal Amount,
	bool IsCancellationFee,
	DateTime? PaymentDate,
	EPaymentMethod? PaymentMethod,
	EInstallmentStatus Status);

