using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Reports;

public sealed record UnitFinancialReportResponse(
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
	IReadOnlyList<PaymentMethodBreakdownResponse> SettledByPaymentMethod,
	IReadOnlyList<UnitOverdueInstallmentResponse> OverdueInstallments);
