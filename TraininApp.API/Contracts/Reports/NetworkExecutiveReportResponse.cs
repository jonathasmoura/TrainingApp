namespace TraininApp.API.Contracts.Reports;

public sealed record NetworkExecutiveReportResponse(
	DateOnly FromDate,
	DateOnly ToDate,
	int TotalUnitsCount,
	int ActiveUnitsCount,
	decimal TotalSettledRevenue,
	decimal TotalPendingRevenue,
	decimal TotalOverdueRevenue,
	decimal NetworkDelinquencyRatePercentage,
	int TotalCheckInsCount,
	int TotalUniqueMembersCheckedInCount,
	IReadOnlyList<NetworkUnitRankingItemResponse> UnitsRanking);
