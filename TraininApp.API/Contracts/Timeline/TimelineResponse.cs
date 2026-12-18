namespace TraininApp.API.Contracts.Timeline;

public sealed record WorkoutItemRequest(
	IReadOnlyList<CreateWorkoutPlanRequest> Items,
	int Page,
	int PageSize,
	int TotalItems,
	int TotalPages,
	bool HasNextPage,
	bool HasPreviousPage);
