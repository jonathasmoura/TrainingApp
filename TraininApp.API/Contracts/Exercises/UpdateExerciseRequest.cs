using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Exercises;

public sealed record UpdateExerciseRequest(string Name, EMuscleGroup PrimaryMuscleGroup, string Equipment, EDifficultyLevel Difficulty, string? VideoUrl);
