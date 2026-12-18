using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed record CloseWorkoutPlanCommand(Guid Id) : ICommand<Result>;