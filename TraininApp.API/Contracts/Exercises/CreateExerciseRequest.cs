using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Exercises;

public sealed record CreateExerciseRequest(string Name, EMuscleGroup PrimaryMuscleGroup, string Equipment, EDifficultyLevel Difficulty, string? VideoUrl);
