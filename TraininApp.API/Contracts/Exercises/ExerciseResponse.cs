namespace TraininApp.API.Contracts.Exercises;

public sealed record ExerciseResponse(Guid Id, string Name, string PrimaryMuscleGroup, string Equipment, string Difficulty, string? VideoUrl, bool Active);
