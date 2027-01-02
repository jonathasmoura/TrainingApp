namespace TraininApp.Application.Dtos;

public sealed record NetworkExecutiveReportDto(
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
	IReadOnlyList<NetworkUnitRankingItemDto> UnitsRanking);