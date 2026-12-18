using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record GetActiveWorkoutPlanByMemberQuery(Guid MemberId) : IQuery<WorkoutPlanDto?>;