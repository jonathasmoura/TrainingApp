using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record UpdateWorkoutPlanCommand(
	Guid Id,
	string Goal,
	string? Notes,
	DateOnly StartDate,
	DateOnly ExpirationDate,
	IReadOnlyList<WorkoutItemCommand> Items) : ICommand<Result<WorkoutPlanDto>>;