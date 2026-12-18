using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.WorkoutPlans;

public sealed record CreateWorkoutPlanRequest(
	[Required] Guid MemberId,
	Guid ProfessionalId,
	[Required, StringLength(200, MinimumLength = 1)] string Goal,
	[StringLength(1000)] string? Notes,
	[Required] DateOnly StartDate,
	[Required] DateOnly ExpirationDate,
	[Required, MinLength(1)] IReadOnlyList<WorkoutItemRequest> Items);
