using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class CancelEnrollmentHandler(
	IEnrollmentRepository enrollmentRepository,
	IMemberRepository memberRepository,
	IPlanRepository planRepository,
	IAcademyUnitRepository unitRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IEnrollmentDomainService enrollmentDomainService,
	IAcademyUnitConcurrencyService concurrencyService,
	TimeProvider timeProvider) : ICommandHandler<CancelEnrollmentCommand, Result<EnrollmentDto>>
{
	private const int MaxLockStabilizationAttempts = 3;

	public async Task<Result<EnrollmentDto>> Handle(CancelEnrollmentCommand command, CancellationToken cancellationToken)
	{
		// Fase 1: Descoberta preliminar leve (AsNoTracking) — não popula ChangeTracker
		var initialEnrollmentIds = await enrollmentRepository.GetUnitIdsAsync(command.EnrollmentId, cancellationToken);
		if (initialEnrollmentIds is null)
			return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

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
					var enrollment = await enrollmentRepository.GetWithInstallmentsAsync(command.EnrollmentId, ct);
					if (enrollment is null)
						return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

					var plan = await planRepository.GetByIdIncludingInactiveAsync(enrollment.PlanId, ct);
					if (plan is null)
						return Result<EnrollmentDto>.Failure("Plan.NotFound", "Plano não encontrado.");

					var member = await memberRepository.GetByIdIncludingInactiveAsync(enrollment.MemberId, ct);
					if (member is null)
						return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

					if (enrollment.HomeUnitId != observedEnrollmentUnitId || member.HomeUnitId != observedMemberUnitId)
					{
						requiresReacquisition = true;
						nextObservedEnrollmentUnitId = enrollment.HomeUnitId;
						nextObservedMemberUnitId = member.HomeUnitId;
						return Result<EnrollmentDto>.Failure("Enrollment.ConcurrencyConflict", "A unidade da matrícula foi alterada durante o cancelamento.");
					}

					var unit = await unitRepository.GetByIdIncludingInactiveAsync(enrollment.HomeUnitId, ct);
					if (unit is null)
						return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

					var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());

					try
					{
						enrollmentDomainService.CancelEnrollment(enrollment, plan, todayLocal);

						using var commitCts = IrreversibleOperationPolicy.CreateCommitTokenSource(commitTimeout);

						await timelineService.AddEnrollmentCancelledAsync(member.Id, enrollment.Id, commitCts.Token);
						await unitOfWork.SaveChangesAsync(commitCts.Token);

						return Result<EnrollmentDto>.Success(EnrollmentDtoMapper.ToDto(enrollment, member, plan, unit));
					}
					catch (DomainException ex)
					{
						return Result<EnrollmentDto>.Failure("Enrollment.BusinessRuleViolation", ex.Message);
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
}
