using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Exercises;

public sealed record UpdateExerciseCommand(Guid Id, string Name, EMuscleGroup PrimaryMuscleGroup, string Equipment, EDifficultyLevel Difficulty, string? VideoUrl) : ICommand<Result<ExerciseDto>>;
