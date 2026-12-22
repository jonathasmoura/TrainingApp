namespace TraininApp.Application.Dtos;

public sealed record UnitExecutiveSummaryDto(
	Guid UnitId,
	DateOnly FromDate,
	DateOnly ToDate,
	int ActiveEnrollmentsCount,
	int FrozenEnrollmentsCount,
	decimal SettledRevenue,
	decimal PendingRevenue,
	decimal OverdueRevenue,
	int CheckInsCount);
