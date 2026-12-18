using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record WorkoutPlanDto(
	Guid Id,
	Guid MemberId,
	Guid ProfessionalId,
	string Goal,
	string? Notes,
	int Version,
	EWorkoutPlanStatus Status,
	bool IsExpired,
	DateOnly StartDate,
	DateOnly ExpirationDate,
	DateTime CreatedAt,
	DateTime? UpdatedAt,
	DateTime? ClosedAt,
	IReadOnlyList<WorkoutItemDto> Items);
