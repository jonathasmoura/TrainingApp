using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record GetWorkoutPlanByIdQuery(Guid Id) : IQuery<WorkoutPlanDto?>;