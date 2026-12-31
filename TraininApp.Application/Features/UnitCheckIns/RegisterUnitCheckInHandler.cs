using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.UnitCheckIns;

public sealed class RegisterUnitCheckInCommandHandler(
	IReadOnlyAcademyContext readContext,
	IUnitCheckInRepository checkInRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IAccessControlDomainService accessControlService,
	IAcademyUnitConcurrencyService concurrencyService,
	TimeProvider timeProvider) : ICommandHandler<RegisterUnitCheckInCommand, Result<UnitCheckInDto>>
{
	public async Task<Result<UnitCheckInDto>> Handle(RegisterUnitCheckInCommand command, CancellationToken cancellationToken)
	{
		var unit = readContext.AcademyUnits.SingleOrDefault(u => u.Id == command.UnitId);
		if (unit is null)
			return Result<UnitCheckInDto>.Failure("unit_not_found", "Unidade da academia não encontrada.");

		var member = readContext.Members.SingleOrDefault(m => m.Id == command.MemberId);
		if (member is null)
			return Result<UnitCheckInDto>.Failure("member_not_found", "Membro não encontrado.");

		var utcNow = timeProvider.GetUtcNow();
		var localDate = unit.GetLocalDate(utcNow);

		if (unit.MaxSimultaneousCapacity.HasValue)
		{
			return await concurrencyService.ExecuteWithUnitLocksAsync(
				[unit.Id],
				ct => ExecuteCheckInCoreAsync(unit, member, utcNow, localDate, command, enforceCapacityLock: true, ct),
				cancellationToken);
		}

		return await ExecuteCheckInCoreAsync(unit, member, utcNow, localDate, command, enforceCapacityLock: false, cancellationToken);
	}

	private async Task<Result<UnitCheckInDto>> ExecuteCheckInCoreAsync(
		AcademyUnit unit,
		Member member,
		DateTimeOffset utcNow,
		DateOnly localDate,
		RegisterUnitCheckInCommand command,
		bool enforceCapacityLock,
		CancellationToken cancellationToken)
	{
		if (await checkInRepository.ExistsAsync(unit.Id, member.Id, localDate, cancellationToken))
			return Result<UnitCheckInDto>.Failure("duplicate_check_in", "O membro já realizou check-in nesta unidade hoje.");

		var enrollment = readContext.Enrollments
			.Where(e => e.MemberId == member.Id && e.Status == EEnrollmentStatus.Active)
			.OrderByDescending(e => e.StartDate)
			.FirstOrDefault();

		if (enrollment is null)
			return Result<UnitCheckInDto>.Failure("member_not_eligible", "O membro não possui matrícula ativa.");

		var installments = readContext.Installments
			.Where(i => i.EnrollmentId == enrollment.Id)
			.ToList();

		foreach (var installment in installments)
		{
			if (!enrollment.Installments.Any(existing => existing.Id == installment.Id))
				enrollment.Installments.Add(installment);
		}

		var plan = readContext.Plans.SingleOrDefault(p => p.Id == enrollment.PlanId);
		if (plan is null)
			return Result<UnitCheckInDto>.Failure("member_not_eligible", "O plano vinculado à matrícula não foi encontrado.");

		var activeCheckInsInWindow = 0;
		if (enforceCapacityLock)
		{
			var windowStartUtc = utcNow.AddMinutes(-unit.DefaultSessionDurationMinutes);
			activeCheckInsInWindow = await checkInRepository.CountActiveInWindowAsync(
				unit.Id,
				windowStartUtc,
				utcNow,
				cancellationToken);
		}

		UnitCheckIn checkIn;
		try
		{
			checkIn = accessControlService.EvaluateAndCreateCheckIn(
				unit,
				member,
				enrollment,
				plan,
				utcNow,
				command.GracePeriodDays,
				command.AuthorizedByUserId,
				activeCheckInsInWindow);
		}
		catch (UnitOperationalGovernanceException ex)
		{
			return Result<UnitCheckInDto>.Failure(ex.ErrorCode, ex.Message);
		}
		catch (ParQInvalidOrExpiredException ex)
		{
			return Result<UnitCheckInDto>.Failure("member_parq_invalid", ex.Message);
		}
		catch (DomainException ex)
		{
			return Result<UnitCheckInDto>.Failure("member_not_eligible", ex.Message);
		}

		try
		{
			await checkInRepository.AddAsync(checkIn, cancellationToken);
			await timelineService.AddUnitCheckInRegisteredAsync(member.Id, unit.Id, checkIn.Id, cancellationToken);
			await unitOfWork.SaveChangesAsync(cancellationToken);

			return Result<UnitCheckInDto>.Success(new UnitCheckInDto(
				checkIn.Id,
				checkIn.UnitId,
				checkIn.MemberId,
				member.Name,
				checkIn.EnrollmentId,
				checkIn.LocalDate,
				checkIn.CheckedInAtUtc,
				checkIn.AuthorizedByUserId));
		}
		catch (UniqueConstraintViolationException)
		{
			return Result<UnitCheckInDto>.Failure("duplicate_check_in", "O membro já realizou check-in nesta unidade hoje.");
		}
	}
}
