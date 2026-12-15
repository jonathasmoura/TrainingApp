using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class UnfreezeEnrollmentHandler(
	IEnrollmentRepository enrollmentRepository,
	IMemberRepository memberRepository,
	IPlanRepository planRepository,
	IAcademyUnitRepository unitRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IEnrollmentDomainService enrollmentDomainService,
	TimeProvider timeProvider) : ICommandHandler<UnfreezeEnrollmentCommand, Result<EnrollmentDto>>
{
	public async Task<Result<EnrollmentDto>> Handle(UnfreezeEnrollmentCommand command, CancellationToken cancellationToken)
	{
		var enrollment = await enrollmentRepository.GetWithInstallmentsAsync(command.EnrollmentId, cancellationToken);
		if (enrollment is null)
			return Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.");

		var unit = await unitRepository.GetByIdIncludingInactiveAsync(enrollment.HomeUnitId, cancellationToken);
		if (unit is null)
			return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

		var member = await memberRepository.GetByIdIncludingInactiveAsync(enrollment.MemberId, cancellationToken);
		if (member is null)
			return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var plan = await planRepository.GetByIdIncludingInactiveAsync(enrollment.PlanId, cancellationToken);
		if (plan is null)
			return Result<EnrollmentDto>.Failure("Plan.NotFound", "Plano não encontrado.");

		var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());

		try
		{
			enrollmentDomainService.UnfreezeEnrollment(enrollment, todayLocal);
			await timelineService.AddEnrollmentUpdatedAsync(member.Id, enrollment.Id, cancellationToken);
			await unitOfWork.SaveChangesAsync(cancellationToken);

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