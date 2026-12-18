using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class CloseWorkoutPlanHandler(
	IWorkoutPlanRepository workoutPlanRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<CloseWorkoutPlanCommand, Result>
{
	public async Task<Result> Handle(CloseWorkoutPlanCommand command, CancellationToken cancellationToken)
	{
		var workoutPlan = await workoutPlanRepository.GetByIdWithItemsAsync(command.Id, cancellationToken);
		if (workoutPlan is null)
			return Result.Failure("workout_plan_not_found", "Ficha de treino não encontrada.");

		try
		{
			workoutPlan.Close(timeProvider.GetUtcNow().UtcDateTime);
			await timelineService.AddWorkoutPlanUpdatedAsync(workoutPlan.MemberId, workoutPlan.ProfessionalId, workoutPlan.Id, cancellationToken);
			await unitOfWork.SaveChangesAsync(cancellationToken);
			return Result.Success();
		}
		catch (DomainException ex)
		{
			return Result.Failure("domain_rule_violation", ex.Message);
		}
	}
}