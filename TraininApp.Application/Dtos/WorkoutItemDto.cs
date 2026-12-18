namespace TraininApp.Application.Dtos;

public sealed record WorkoutItemDto(
	Guid Id,
	Guid ExerciseId,
	string ExerciseName,
	string Split,
	int Order,
	int Sets,
	int Repetitions,
	decimal? Weight,
	int RestSeconds,
	string? Notes);
