namespace TraininApp.API.Contracts.Timeline;

public sealed record TimelineResponse(
	IReadOnlyList<TimelineEntryResponse> Items,
	int Page,
	int PageSize,
	int TotalItems,
	int TotalPages,
	bool HasNextPage,
	bool HasPreviousPage);
