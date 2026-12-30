namespace TraininApp.Application.Dtos;

public sealed record UnitFinancialReportDto(
	Guid UnitId,
	string UnitName,
	DateOnly FromDate,
	DateOnly ToDate,
	decimal TotalSettledRevenue,
	decimal RegularSettledRevenue,
	decimal CancellationFeeSettledRevenue,
	int SettledInstallmentsCount,
	decimal TotalPendingRevenue,
	int PendingInstallmentsCount,
	decimal TotalOverdueRevenue,
	int OverdueInstallmentsCount,
	decimal DelinquencyRatePercentage,
	IReadOnlyList<PaymentMethodBreakdownDto> SettledByPaymentMethod,
	IReadOnlyList<UnitOverdueInstallmentDto> OverdueInstallments);

