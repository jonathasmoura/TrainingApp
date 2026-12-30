using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record PaymentMethodBreakdownDto(
	EPaymentMethod PaymentMethod,
	int InstallmentsCount,
	decimal TotalAmount);

