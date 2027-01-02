namespace TraininApp.Application.Dtos;

public sealed record NetworkUnitRankingItemDto(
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