using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record CreateWorkoutPlanCommand(
	Guid MemberId,
	Guid ProfessionalId,
	string Goal,
	string? Notes,
	DateOnly StartDate,
	DateOnly ExpirationDate,
	IReadOnlyList<WorkoutItemCommand> Items) : ICommand<Result<WorkoutPlanDto>>;