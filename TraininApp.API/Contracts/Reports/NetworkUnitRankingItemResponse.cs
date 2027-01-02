namespace TraininApp.API.Contracts.Reports;

public sealed record NetworkUnitRankingItemResponse(
	int Rank,
	Guid UnitId,
	string UnitCode,
	string UnitName,
	bool IsActive,
	decimal SettledRevenue,
	decimal PendingRevenue,
	decimal OverdueRevenue,
	decimal DelinquencyRatePercentage,
	decimal RevenueSharePercentage,
	int CheckInsCount,
	int UniqueMembersCheckedInCount);
