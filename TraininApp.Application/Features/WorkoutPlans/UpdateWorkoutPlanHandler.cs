using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;
using TraininApp.Domain.ValueObjects;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class UpdateWorkoutPlanHandler(
	IWorkoutPlanRepository workoutPlanRepository,
	IWorkoutPlanDomainService workoutPlanDomainService,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<UpdateWorkoutPlanCommand, Result<WorkoutPlanDto>>
{
	public async Task<Result<WorkoutPlanDto>> Handle(UpdateWorkoutPlanCommand command, CancellationToken cancellationToken)
	{
		var workoutPlan = await workoutPlanRepository.GetByIdWithItemsAsync(command.Id, cancellationToken);
		if (workoutPlan is null)
			return Result<WorkoutPlanDto>.Failure("workout_plan_not_found", "Ficha de treino não encontrada.");

		var member = await workoutPlanRepository.GetMemberForPrescriptionAsync(workoutPlan.MemberId, cancellationToken);
		if (member is null)
			return Result<WorkoutPlanDto>.Failure("member_not_found", "Membro não encontrado.");

		var professional = await workoutPlanRepository.GetProfessionalForPrescriptionAsync(workoutPlan.ProfessionalId, cancellationToken);
		if (professional is null)
			return Result<WorkoutPlanDto>.Failure("professional_not_found", "Profissional não encontrado.");

		var exercisesById = await WorkoutPlanExerciseResolver.ResolveActiveExercisesAsync(
			workoutPlanRepository,
			command.Items.Select(i => i.ExerciseId),
			cancellationToken);

		if (exercisesById is null)
			return Result<WorkoutPlanDto>.Failure("exercise_not_found", "Um ou mais exercícios informados não existem ou estão inativos.");

		var utcNow = timeProvider.GetUtcNow().UtcDateTime;
		var today = DateOnly.FromDateTime(utcNow);

		try
		{
			workoutPlanDomainService.ValidatePrescription(member, professional, today);
		}
		catch (DomainException ex)
		{
			return Result<WorkoutPlanDto>.Failure("prescription_not_allowed", ex.Message);
		}

		try
		{
			var previousItems = workoutPlan.Items.ToList();
			var inputs = command.Items
				.OrderBy(i => i.Split)
				.ThenBy(i => i.Order)
				.Select(i => new WorkoutItemInput(i.ExerciseId, i.Split, i.Order, i.Sets, i.Repetitions, i.Weight, i.RestSeconds, i.Notes));

			workoutPlan.Update(command.Goal, command.StartDate, command.ExpirationDate, command.Notes, inputs, utcNow);
			workoutPlanRepository.SyncItems(workoutPlan, previousItems);

			await timelineService.AddWorkoutPlanUpdatedAsync(workoutPlan.MemberId, workoutPlan.ProfessionalId, workoutPlan.Id, cancellationToken);
			await unitOfWork.SaveChangesAsync(cancellationToken);

			var dto = WorkoutPlanMapper.ToDto(workoutPlan, exercisesById, today);
			return Result<WorkoutPlanDto>.Success(dto);
		}
		catch (DomainException ex)
		{
			return Result<WorkoutPlanDto>.Failure("domain_rule_violation", ex.Message);
		}
	}
}