namespace TraininApp.Application.Dtos;

public sealed record UnitDailyCheckInSummaryDto(
	DateOnly LocalDate,
	int CheckInsCount,
	int UniqueMembersCount);