using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

public sealed class SwitchPlanHandler(
	IEnrollmentRepository enrollmentRepository,
	IMemberRepository memberRepository,
	IPlanRepository planRepository,
	IAcademyUnitRepository unitRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IEnrollmentDomainService enrollmentDomainService,
	IAcademyUnitConcurrencyService concurrencyService,
	TimeProvider timeProvider) : ICommandHandler<SwitchPlanCommand, Result<EnrollmentDto>>
{
	private const int MaxLockStabilizationAttempts = 3;

	public async Task<Result<EnrollmentDto>> Handle(SwitchPlanCommand command, CancellationToken cancellationToken)
	{
		// Fase 1: Descoberta preliminar leve (AsNoTracking) — não popula ChangeTracker
		var initialEnrollmentIds = await enrollmentRepository.GetUnitIdsAsync(command.EnrollmentId, cancellationToken);
		if (initialEnrollmentIds is null)
			return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

		var newPlan = await planRepository.GetByIdIncludingInactiveAsync(command.NewPlanId, cancellationToken);
		if (newPlan is null)
			return Result<EnrollmentDto>.Failure("Plan.NotFound", "Novo plano não encontrado.");

		var initialMemberUnitId = await memberRepository.GetHomeUnitIdAsync(initialEnrollmentIds.Value.MemberId, cancellationToken);
		if (initialMemberUnitId is null)
			return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var observedEnrollmentUnitId = initialEnrollmentIds.Value.HomeUnitId;
		var observedMemberUnitId = initialMemberUnitId.Value;
		var commitTimeout = ((IIrreversibleCommand)command).CommitTimeout;

		for (var attempt = 1; attempt <= MaxLockStabilizationAttempts; attempt++)
		{
			var unitsToLock = new[] { observedEnrollmentUnitId, observedMemberUnitId };
			var requiresReacquisition = false;
			var nextObservedEnrollmentUnitId = observedEnrollmentUnitId;
			var nextObservedMemberUnitId = observedMemberUnitId;

			var attemptResult = await concurrencyService.ExecuteWithUnitLocksAsync(
				unitsToLock,
				async ct =>
				{
					// Fase 2: Releitura rastreada exclusivamente dentro do escopo protegido pelo lock
					var currentEnrollment = await enrollmentRepository.GetWithInstallmentsAsync(command.EnrollmentId, ct);
					if (currentEnrollment is null)
						return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

					var member = await memberRepository.GetByIdIncludingInactiveAsync(currentEnrollment.MemberId, ct);
					if (member is null)
						return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

					if (currentEnrollment.HomeUnitId != observedEnrollmentUnitId || member.HomeUnitId != observedMemberUnitId)
					{
						requiresReacquisition = true;
						nextObservedEnrollmentUnitId = currentEnrollment.HomeUnitId;
						nextObservedMemberUnitId = member.HomeUnitId;
						return Result<EnrollmentDto>.Failure("Enrollment.ConcurrencyConflict", "A unidade da matrícula foi alterada durante a troca de plano.");
					}

					var unit = await unitRepository.GetByIdIncludingInactiveAsync(currentEnrollment.HomeUnitId, ct);
					if (unit is null)
						return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

					var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());
					var startDate = command.StartDate ?? todayLocal;

					try
					{
						var switchResult = enrollmentDomainService.SwitchPlan(
							currentEnrollment: currentEnrollment,
							member: member,
							newPlan: newPlan,
							unit: unit,
							startDate: startDate,
							todayLocal: todayLocal,
							waiveEnrollmentFee: command.WaiveEnrollmentFee);

						using var commitCts = IrreversibleOperationPolicy.CreateCommitTokenSource(commitTimeout);

						enrollmentRepository.Add(switchResult.NewEnrollment);
						await timelineService.AddEnrollmentUpdatedAsync(member.Id, switchResult.ClosedEnrollment.Id, commitCts.Token);
						await timelineService.AddEnrollmentCreatedAsync(member.Id, switchResult.NewEnrollment.Id, commitCts.Token);
						await unitOfWork.SaveChangesAsync(commitCts.Token);

						return Result<EnrollmentDto>.Success(EnrollmentDtoMapper.ToDto(switchResult.NewEnrollment, member, newPlan, unit));
					}
					catch (DomainException ex)
					{
						return Result<EnrollmentDto>.Failure("Enrollment.BusinessRuleViolation", ex.Message);
					}
					catch (UniqueConstraintViolationException ex) when (IsEnrollmentMemberUniqueViolation(ex))
					{
						return Result<EnrollmentDto>.Failure("Enrollment.AlreadyActive", "O membro já possui outra matrícula ativa ou trancada.");
					}
					catch (ConcurrencyConflictException ex)
					{
						return Result<EnrollmentDto>.Failure("Enrollment.ConcurrencyConflict", ex.Message);
					}
				},
				cancellationToken);

			if (!requiresReacquisition)
				return attemptResult;

			observedEnrollmentUnitId = nextObservedEnrollmentUnitId;
			observedMemberUnitId = nextObservedMemberUnitId;
		}

		return Result<EnrollmentDto>.Failure(
			"Enrollment.ConcurrencyConflict",
			"Não foi possível estabilizar a unidade da matrícula devido a transferências simultâneas. Tente novamente.");
	}

	private static bool IsEnrollmentMemberUniqueViolation(UniqueConstraintViolationException exception)
	{
		return exception.ConstraintName?.Contains("IX_Enrollments_MemberId", StringComparison.OrdinalIgnoreCase) == true
			|| exception.ConstraintName?.Contains("Enrollments.MemberId", StringComparison.OrdinalIgnoreCase) == true;
	}
}