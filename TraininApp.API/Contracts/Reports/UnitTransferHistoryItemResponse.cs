using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Reports;

public sealed record UnitTransferHistoryItemResponse(
	Guid TimelineEntryId,
	Guid MemberId,
	string MemberName,
	string Direction,
	Guid? CounterpartyUnitId,
	string? CounterpartyUnitName,
	DateTime OccurredAtUtc,
	DateOnly LocalDate);
