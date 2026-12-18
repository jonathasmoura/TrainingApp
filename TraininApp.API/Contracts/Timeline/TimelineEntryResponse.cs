namespace TraininApp.API.Contracts.Timeline;

public sealed record CreateWorkoutPlanRequest(
	Guid Id,
	Guid? MemberId,
	Guid? ProfessionalId,
	string EventType,
	string Title,
	string Description,
	DateTime OccurredAtUtc,
	Guid? RelatedEntityId,
	string? RelatedEntityType);
