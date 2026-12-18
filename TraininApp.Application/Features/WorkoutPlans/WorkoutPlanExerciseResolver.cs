using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.WorkoutPlans;

internal static class WorkoutPlanExerciseResolver
{
	public static async Task<Dictionary<Guid, string>?> ResolveActiveExercisesAsync(
		IWorkoutPlanRepository repository,
		IEnumerable<Guid> exerciseIds,
		CancellationToken cancellationToken)
	{
		var distinctIds = exerciseIds.Distinct().ToArray();
		if (distinctIds.Length == 0)
			return [];

		var exercises = await repository.GetActiveExerciseNamesAsync(distinctIds, cancellationToken);
		return exercises.Count == distinctIds.Length ? exercises : null;
	}
}
