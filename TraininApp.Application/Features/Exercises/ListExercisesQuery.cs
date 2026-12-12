using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Exercises;

public sealed record ListExercisesQuery(int Page = 1, int PageSize = 20, bool? Active = null, EMuscleGroup? MuscleGroup = null, EDifficultyLevel? Difficulty = null, string? Search = null) : IQuery<PagedResult<ExerciseDto>>;
