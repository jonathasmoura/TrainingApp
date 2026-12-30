using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class CreateEnrollmentHandler(
	IMemberRepository memberRepository,
	IPlanRepository planRepository,
	IAcademyUnitRepository unitRepository,
	IEnrollmentRepository enrollmentRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IEnrollmentDomainService enrollmentDomainService,
	IAcademyUnitConcurrencyService concurrencyService,
	TimeProvider timeProvider) : ICommandHandler<CreateEnrollmentCommand, Result<EnrollmentDto>>
{
	private const int MaxLockStabilizationAttempts = 3;

	public async Task<Result<EnrollmentDto>> Handle(CreateEnrollmentCommand command, CancellationToken cancellationToken)
	{
		// Fase 1: Descoberta preliminar leve (AsNoTracking) — não popula ChangeTracker
		var initialMemberHomeUnitId = await memberRepository.GetHomeUnitIdAsync(command.MemberId, cancellationToken);
		if (initialMemberHomeUnitId is null)
			return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var plan = await planRepository.GetByIdIncludingInactiveAsync(command.PlanId, cancellationToken);
		if (plan is null)
			return Result<EnrollmentDto>.Failure("Plan.NotFound", "Plano não encontrado.");

		var observedMemberHomeUnitId = initialMemberHomeUnitId.Value;

		for (var attempt = 1; attempt <= MaxLockStabilizationAttempts; attempt++)
		{
			var candidateTargetUnitId = command.HomeUnitId ?? observedMemberHomeUnitId;
			var unitsToLock = new[] { observedMemberHomeUnitId, candidateTargetUnitId };
			var requiresReacquisition = false;
			Guid updatedObservedHomeUnitId = observedMemberHomeUnitId;

			var attemptResult = await concurrencyService.ExecuteWithUnitLocksAsync(
				unitsToLock,
				async ct =>
				{
					// Fase 2: Releitura rastreada exclusivamente dentro do escopo protegido pelo lock
					var member = await memberRepository.GetByIdIncludingInactiveAsync(command.MemberId, ct);
					if (member is null)
						return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

					if (member.HomeUnitId != observedMemberHomeUnitId)
					{
						requiresReacquisition = true;
						updatedObservedHomeUnitId = member.HomeUnitId;
						return Result<EnrollmentDto>.Failure("Enrollment.ConcurrencyConflict", "A unidade de origem do membro foi alterada durante a matrícula.");
					}

					var effectiveTargetUnitId = command.HomeUnitId ?? member.HomeUnitId;
					var unit = await unitRepository.GetByIdIncludingInactiveAsync(effectiveTargetUnitId, ct);
					if (unit is null)
						return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

					var hasOngoing = await enrollmentRepository.HasOngoingEnrollmentAsync(member.Id, ct);
					var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());
					var startDate = command.StartDate ?? todayLocal;

					if (startDate < todayLocal)
						return Result<EnrollmentDto>.Failure("Enrollment.InvalidStartDate", "A data de início não pode ser no passado.");

					try
					{
						var enrollment = enrollmentDomainService.CreateEnrollment(
							member: member,
							plan: plan,
							unit: unit,
							startDate: startDate,
							hasOngoingEnrollment: hasOngoing,
							today: todayLocal);

						enrollmentRepository.Add(enrollment);
						await timelineService.AddEnrollmentCreatedAsync(member.Id, enrollment.Id, ct);
						await unitOfWork.SaveChangesAsync(ct);

						return Result<EnrollmentDto>.Success(EnrollmentDtoMapper.ToDto(enrollment, member, plan, unit));
					}
					catch (DomainException ex)
					{
						return Result<EnrollmentDto>.Failure("Enrollment.BusinessRuleViolation", ex.Message);
					}
					catch (UniqueConstraintViolationException ex) when (IsEnrollmentMemberUniqueViolation(ex))
					{
						return Result<EnrollmentDto>.Failure("Enrollment.AlreadyActive", "O membro já possui uma matrícula ativa ou trancada.");
					}
					catch (ConcurrencyConflictException ex)
					{
						return Result<EnrollmentDto>.Failure("Enrollment.ConcurrencyConflict", ex.Message);
					}
				},
				cancellationToken);

			if (!requiresReacquisition)
				return attemptResult;

			observedMemberHomeUnitId = updatedObservedHomeUnitId;
		}

		return Result<EnrollmentDto>.Failure(
			"Enrollment.ConcurrencyConflict",
			"Não foi possível estabilizar a unidade do membro devido a transferências simultâneas. Tente novamente.");
	}

	private static bool IsEnrollmentMemberUniqueViolation(UniqueConstraintViolationException exception)
	{
		return exception.ConstraintName?.Contains("IX_Enrollments_MemberId", StringComparison.OrdinalIgnoreCase) == true
			|| exception.ConstraintName?.Contains("Enrollments.MemberId", StringComparison.OrdinalIgnoreCase) == true;
	}
}
