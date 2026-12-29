using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;
using TraininApp.Domain.Services;

namespace TraininApp.Application.Features.Members;

public sealed class ChangeMemberHomeUnitHandler(
	IMemberRepository memberRepository,
	IAcademyUnitRepository academyUnitRepository,
	IEnrollmentRepository enrollmentRepository,
	IMemberTransferDomainService transferDomainService,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<ChangeMemberHomeUnitCommand, Result>
{
	public async Task<Result> Handle(ChangeMemberHomeUnitCommand command, CancellationToken cancellationToken)
	{
		var member = await memberRepository.GetByIdIncludingInactiveAsync(command.MemberId, cancellationToken);
		if (member is null)
			return Result.Failure("Member.NotFound", "Membro não encontrado.");

		if (!member.Active)
			return Result.Failure("Member.TransferConflict", "Não é possível transferir um membro inativo.");

		var targetUnit = await academyUnitRepository.GetByIdIncludingInactiveAsync(command.TargetHomeUnitId, cancellationToken);
		if (targetUnit is null)
			return Result.Failure("AcademyUnit.NotFound", "Unidade de destino não encontrada.");

		if (!targetUnit.Active)
			return Result.Failure("AcademyUnit.Inactive", "Não é possível transferir o membro para uma unidade inativa.");

		var ongoingEnrollment = await enrollmentRepository.GetOngoingWithInstallmentsByMemberIdAsync(member.Id, cancellationToken);

		if (member.HomeUnitId == targetUnit.Id &&
			(ongoingEnrollment is null || ongoingEnrollment.HomeUnitId == targetUnit.Id))
		{
			return Result.Success();
		}

		var currentUnit = await academyUnitRepository.GetByIdIncludingInactiveAsync(member.HomeUnitId, cancellationToken);
		if (currentUnit is null)
			return Result.Failure("AcademyUnit.NotFound", "Unidade de origem atual do membro não encontrada.");

		var utcNow = timeProvider.GetUtcNow().UtcDateTime;

		MemberTransferResult transferResult;
		try
		{
			transferResult = transferDomainService.TransferHomeUnit(
				member,
				currentUnit,
				targetUnit,
				ongoingEnrollment,
				utcNow);
		}
		catch (DomainException ex)
		{
			return Result.Failure("Member.TransferConflict", ex.Message);
		}

		if (!transferResult.Changed)
			return Result.Success();

		memberRepository.Update(member);
		if (transferResult.EnrollmentUpdated && ongoingEnrollment is not null)
			enrollmentRepository.Update(ongoingEnrollment);

		await timelineService.AddMemberHomeUnitTransferredAsync(
			member.Id,
			transferResult.PreviousHomeUnitId,
			transferResult.NewHomeUnitId,
			command.PerformedByUserId,
			cancellationToken);

		await unitOfWork.SaveChangesAsync(cancellationToken);

		return Result.Success();
	}
}