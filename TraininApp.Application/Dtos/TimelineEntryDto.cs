namespace TraininApp.Application.Dtos;

public sealed record TimelineEntryDto(
	Guid Id,
	Guid? MemberId,
	Guid? ProfessionalId,
	string EventType,
	string Title,
	string Description,
	DateTime OccurredAtUtc,
	Guid? RelatedEntityId,
	string? RelatedEntityType);
