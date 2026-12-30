namespace TraininApp.Application.Dtos;

public sealed record UnitTransferHistoryItemDto(
	Guid TimelineEntryId,
	Guid MemberId,
	string MemberName,
	string Direction,
	Guid? CounterpartyUnitId,
	string? CounterpartyUnitName,
	DateTime OccurredAtUtc,
	DateOnly LocalDate);

