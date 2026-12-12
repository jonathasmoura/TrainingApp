using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Exercises;

public sealed record DeleteExerciseCommand(Guid Id) : ICommand<Result>;
