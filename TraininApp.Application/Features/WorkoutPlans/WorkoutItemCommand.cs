using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record WorkoutItemCommand(
	Guid ExerciseId,
	string Split,
	int Order,
	int Sets,
	int Repetitions,
	decimal? Weight,
	int RestSeconds,
	string? Notes = null);
