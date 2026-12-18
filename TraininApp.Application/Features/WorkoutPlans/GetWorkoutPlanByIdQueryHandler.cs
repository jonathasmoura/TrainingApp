using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class GetWorkoutPlanByIdQueryHandler(
	IWorkoutPlanRepository workoutPlanRepository) : IQueryHandler<GetWorkoutPlanByIdQuery, WorkoutPlanDto?>
{
	public Task<WorkoutPlanDto?> Handle(GetWorkoutPlanByIdQuery query, CancellationToken cancellationToken)
		=> workoutPlanRepository.GetDtoByIdAsync(query.Id, cancellationToken);
}