namespace TraininApp.API.Contracts.Reports;
public sealed record UnitExecutiveSummaryResponse(
	Guid UnitId,
	DateOnly FromDate,
	DateOnly ToDate,
	int ActiveEnrollmentsCount,
	int FrozenEnrollmentsCount,
	decimal SettledRevenue,
	decimal PendingRevenue,
	decimal OverdueRevenue,
	int CheckInsCount);
