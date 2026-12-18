using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class GetActiveWorkoutPlanByMemberQueryHandler(
	IWorkoutPlanRepository workoutPlanRepository) : IQueryHandler<GetActiveWorkoutPlanByMemberQuery, WorkoutPlanDto?>
{
	public Task<WorkoutPlanDto?> Handle(GetActiveWorkoutPlanByMemberQuery query, CancellationToken cancellationToken)
		=> workoutPlanRepository.GetActiveDtoByMemberIdAsync(query.MemberId, cancellationToken);
}