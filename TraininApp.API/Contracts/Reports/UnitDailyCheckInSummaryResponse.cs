using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Reports;

public sealed record UnitDailyCheckInSummaryResponse(
	DateOnly LocalDate,
	int CheckInsCount,
	int UniqueMembersCount);
