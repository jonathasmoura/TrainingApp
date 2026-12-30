using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Reports;

public sealed record PaymentMethodBreakdownResponse(
	EPaymentMethod PaymentMethod,
	int InstallmentsCount,
	decimal TotalAmount);
