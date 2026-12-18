using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;
using TraininApp.Domain.ValueObjects;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class CreateWorkoutPlanHandler(
	IWorkoutPlanRepository workoutPlanRepository,
	IWorkoutPlanDomainService workoutPlanDomainService,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<CreateWorkoutPlanCommand, Result<WorkoutPlanDto>>
{
	public Task<Result<WorkoutPlanDto>> Handle(CreateWorkoutPlanCommand command, CancellationToken cancellationToken)
		=> workoutPlanRepository.ExecuteSerializableAsync(async ct =>
		{
			var member = await workoutPlanRepository.GetMemberForPrescriptionAsync(command.MemberId, ct);
			if (member is null)
				return Result<WorkoutPlanDto>.Failure("member_not_found", "Membro não encontrado.");

			var professional = await workoutPlanRepository.GetProfessionalForPrescriptionAsync(command.ProfessionalId, ct);
			if (professional is null)
				return Result<WorkoutPlanDto>.Failure("professional_not_found", "Profissional não encontrado.");

			var hasActiveEnrollment = await workoutPlanRepository.HasActiveEnrollmentAsync(command.MemberId, command.StartDate, ct);
			if (!hasActiveEnrollment)
				return Result<WorkoutPlanDto>.Failure(
					"member_not_eligible",
					"O membro não possui matrícula ativa e vigente para receber uma prescrição de treino.");

			var exercisesById = await WorkoutPlanExerciseResolver.ResolveActiveExercisesAsync(
				workoutPlanRepository,
				command.Items.Select(i => i.ExerciseId),
				ct);

			if (exercisesById is null)
				return Result<WorkoutPlanDto>.Failure("exercise_not_found", "Um ou mais exercícios informados não existem ou estão inativos.");

			var utcNow = timeProvider.GetUtcNow().UtcDateTime;
			var today = DateOnly.FromDateTime(utcNow);

			try
			{
				workoutPlanDomainService.ValidatePrescription(member, professional, command.StartDate);

				var currentActive = await workoutPlanRepository.GetActiveByMemberIdAsync(command.MemberId, ct);
				if (currentActive is not null)
					currentActive.Supersede(utcNow);

				var maxVersion = await workoutPlanRepository.GetMaxVersionByMemberIdAsync(command.MemberId, ct);
				var itemInputs = command.Items
					.OrderBy(i => i.Split)
					.ThenBy(i => i.Order)
					.Select(i => new WorkoutItemInput(
						i.ExerciseId,
						i.Split,
						i.Order,
						i.Sets,
						i.Repetitions,
						i.Weight,
						i.RestSeconds,
						i.Notes));

				var newPlan = WorkoutPlan.Create(
					command.MemberId,
					command.ProfessionalId,
					command.Goal,
					command.StartDate,
					command.ExpirationDate,
					itemInputs,
					version: maxVersion + 1,
					notes: command.Notes,
					utcNow: utcNow);

				workoutPlanRepository.Add(newPlan);
				await timelineService.AddWorkoutPlanCreatedAsync(newPlan.MemberId, newPlan.ProfessionalId, newPlan.Id, ct);
				await unitOfWork.SaveChangesAsync(ct);

				var dto = WorkoutPlanMapper.ToDto(newPlan, exercisesById, today);

				return Result<WorkoutPlanDto>.Success(dto);
			}
			catch (DomainException ex)
			{
				return Result<WorkoutPlanDto>.Failure("prescription_not_allowed", ex.Message);
			}
		}, cancellationToken);
}