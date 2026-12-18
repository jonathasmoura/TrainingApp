using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record GetWorkoutPlanHistoryByMemberQuery(Guid MemberId, int Page = 1, int PageSize = 10) : IQuery<PagedResult<WorkoutPlanDto>>;