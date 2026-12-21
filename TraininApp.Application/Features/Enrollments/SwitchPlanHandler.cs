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
	TimeProvider timeProvider) : ICommandHandler<SwitchPlanCommand, Result<EnrollmentDto>>
{
	public async Task<Result<EnrollmentDto>> Handle(SwitchPlanCommand command, CancellationToken cancellationToken)
	{
		// Fase 1: Leituras iniciais — honram RequestAborted
		var currentEnrollment = await enrollmentRepository.GetWithInstallmentsAsync(command.EnrollmentId, cancellationToken);
		if (currentEnrollment is null)
			return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

		var newPlan = await planRepository.GetByIdIncludingInactiveAsync(command.NewPlanId, cancellationToken);
		if (newPlan is null)
			return Result<EnrollmentDto>.Failure("Plan.NotFound", "Novo plano não encontrado.");

		var member = await memberRepository.GetByIdIncludingInactiveAsync(currentEnrollment.MemberId, cancellationToken);
		if (member is null)
			return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var unit = await unitRepository.GetByIdIncludingInactiveAsync(currentEnrollment.HomeUnitId, cancellationToken);
		if (unit is null)
			return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

		var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());
		var startDate = command.StartDate ?? todayLocal;
		var commitTimeout = ((IIrreversibleCommand)command).CommitTimeout;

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

			// Ponto de não retorno atingido: commit protegido com timeout da aplicação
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
		catch (UniqueConstraintViolationException)
		{
			return Result<EnrollmentDto>.Failure("Enrollment.AlreadyActive", "O membro já possui outra matrícula ativa ou trancada.");
		}
		catch (ConcurrencyConflictException ex)
		{
			return Result<EnrollmentDto>.Failure("Enrollment.ConcurrencyConflict", ex.Message);
		}
	}
}