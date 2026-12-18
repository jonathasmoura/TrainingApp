using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class GetWorkoutPlanHistoryByMemberQueryHandler(
	IWorkoutPlanRepository workoutPlanRepository) : IQueryHandler<GetWorkoutPlanHistoryByMemberQuery, PagedResult<WorkoutPlanDto>>
{
	public Task<PagedResult<WorkoutPlanDto>> Handle(GetWorkoutPlanHistoryByMemberQuery query, CancellationToken cancellationToken)
		=> workoutPlanRepository.GetHistoryByMemberIdAsync(query.MemberId, query.Page, query.PageSize, cancellationToken);
}