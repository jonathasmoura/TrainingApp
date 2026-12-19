using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.UnitCheckIns
{
	public sealed class RegisterUnitCheckInHandler(
	IAcademyUnitRepository academyUnitRepository,
	IMemberRepository memberRepository,
	IEnrollmentRepository enrollmentRepository,
	IPlanRepository planRepository,
	IUnitCheckInRepository unitCheckInRepository,
	IAccessControlDomainService accessControlDomainService,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<RegisterUnitCheckInCommand, Result<UnitCheckInDto>>
	{
		public async Task<Result<UnitCheckInDto>> Handle(RegisterUnitCheckInCommand command, CancellationToken cancellationToken)
		{
			var unit = await academyUnitRepository.GetByIdAsync(command.UnitId, cancellationToken);
			if (unit is null)
				return Result<UnitCheckInDto>.Failure("unit_not_found", "Unidade não encontrada.");

			var member = await memberRepository.GetByIdAsync(command.MemberId, cancellationToken);
			if (member is null)
				return Result<UnitCheckInDto>.Failure("member_not_found", "Membro não encontrado.");

			var activeEnrollment = await enrollmentRepository.GetActiveWithInstallmentsByMemberIdAsync(command.MemberId, cancellationToken);
			if (activeEnrollment is null)
				return Result<UnitCheckInDto>.Failure("enrollment_not_eligible", "O membro não possui matrícula ativa.");

			var plan = await planRepository.GetByIdAsync(activeEnrollment.PlanId, cancellationToken);
			if (plan is null)
				return Result<UnitCheckInDto>.Failure("plan_not_found", "Plano da matrícula não encontrado.");

			var utcNow = timeProvider.GetUtcNow();
			var localDate = unit.GetLocalDate(utcNow);

			if (await unitCheckInRepository.ExistsAsync(unit.Id, member.Id, localDate, cancellationToken))
				return Result<UnitCheckInDto>.Failure("duplicate_check_in", "O membro já realizou check-in nesta unidade na data de hoje.");

			try
			{
				var checkIn = accessControlDomainService.EvaluateAndCreateCheckIn(
					unit: unit,
					member: member,
					enrollment: activeEnrollment,
					plan: plan,
					utcNow: utcNow,
					gracePeriodDays: command.GracePeriodDays,
					authorizedByUserId: command.AuthorizedByUserId);

				await unitCheckInRepository.AddAsync(checkIn, cancellationToken);
				await timelineService.AddUnitCheckInRegisteredAsync(member.Id, unit.Id, checkIn.Id, cancellationToken);
				await unitOfWork.SaveChangesAsync(cancellationToken);

				var dto = new UnitCheckInDto(
					checkIn.Id,
					checkIn.UnitId,
					checkIn.MemberId,
					checkIn.EnrollmentId,
					checkIn.CheckedInAtUtc,
					checkIn.LocalDate,
					checkIn.AuthorizedByUserId);

				return Result<UnitCheckInDto>.Success(dto);
			}
			catch (DomainException ex)
			{
				return Result<UnitCheckInDto>.Failure("access_denied_by_rule", ex.Message);
			}
		}
	}
}
