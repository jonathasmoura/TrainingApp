using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.WorkoutPlans;

public sealed record WorkoutItemRequest(
	[Required] Guid ExerciseId,
	[Required, StringLength(30, MinimumLength = 1)] string Split,
	[Range(1, int.MaxValue)] int Order,
	[Range(1, 20)] int Sets,
	[Range(1, 200)] int Repetitions,
	[Range(0, double.MaxValue)] decimal? Weight,
	[Range(0, 600)] int RestSeconds,
	[StringLength(300)] string? Notes = null);
