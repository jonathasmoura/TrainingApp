using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.WorkoutPlans;

internal static class WorkoutPlanMapper
{
	public static WorkoutPlanDto ToDto(
		WorkoutPlan plan,
		IReadOnlyDictionary<Guid, string> exerciseNames,
		DateOnly today)
		=> new(
			plan.Id,
			plan.MemberId,
			plan.ProfessionalId,
			plan.Goal,
			plan.Notes,
			plan.Version,
			plan.Status,
			plan.IsExpired(today),
			plan.StartDate,
			plan.ExpirationDate,
			plan.CreatedAt,
			plan.UpdatedAt,
			plan.ClosedAt,
			plan.Items
				.OrderBy(i => i.Split)
				.ThenBy(i => i.Order)
				.Select(i => new WorkoutItemDto(
					i.Id,
					i.ExerciseId,
					exerciseNames.GetValueOrDefault(i.ExerciseId, string.Empty),
					i.Split,
					i.Order,
					i.Sets,
					i.Repetitions,
					i.Weight,
					i.RestSeconds,
					i.Notes))
				.ToList());
}