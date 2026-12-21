using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

public sealed class CancelEnrollmentHandler(
	IEnrollmentRepository enrollmentRepository,
	IMemberRepository memberRepository,
	IPlanRepository planRepository,
	IAcademyUnitRepository unitRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IEnrollmentDomainService enrollmentDomainService,
	TimeProvider timeProvider) : ICommandHandler<CancelEnrollmentCommand, Result<EnrollmentDto>>
{
	public async Task<Result<EnrollmentDto>> Handle(CancelEnrollmentCommand command, CancellationToken cancellationToken)
	{
		// Fase 1: Leituras iniciais — honram RequestAborted
		var enrollment = await enrollmentRepository.GetWithInstallmentsAsync(command.EnrollmentId, cancellationToken);
		if (enrollment is null)
			return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

		var plan = await planRepository.GetByIdIncludingInactiveAsync(enrollment.PlanId, cancellationToken);
		if (plan is null)
			return Result<EnrollmentDto>.Failure("Plan.NotFound", "Plano não encontrado.");

		var unit = await unitRepository.GetByIdIncludingInactiveAsync(enrollment.HomeUnitId, cancellationToken);
		if (unit is null)
			return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

		var member = await memberRepository.GetByIdIncludingInactiveAsync(enrollment.MemberId, cancellationToken);
		if (member is null)
			return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());
		var commitTimeout = ((IIrreversibleCommand)command).CommitTimeout;

		try
		{
			enrollmentDomainService.CancelEnrollment(enrollment, plan, todayLocal);

			// Ponto de não retorno atingido: commit protegido com timeout da aplicação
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
	}
}