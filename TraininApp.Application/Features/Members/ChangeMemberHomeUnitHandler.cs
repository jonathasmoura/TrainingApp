using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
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
	IAcademyUnitConcurrencyService concurrencyService,
	TimeProvider timeProvider) : ICommandHandler<ChangeMemberHomeUnitCommand, Result<MemberHomeUnitTransferDto>>
{
	private const int MaxLockStabilizationAttempts = 3;

	public async Task<Result<MemberHomeUnitTransferDto>> Handle(ChangeMemberHomeUnitCommand command, CancellationToken cancellationToken)
	{
		// Fase 1: Descoberta preliminar leve (AsNoTracking) — não popula ChangeTracker
		var initialHomeUnitId = await memberRepository.GetHomeUnitIdAsync(command.MemberId, cancellationToken);
		if (initialHomeUnitId is null)
			return Result<MemberHomeUnitTransferDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var observedHomeUnitId = initialHomeUnitId.Value;

		for (var attempt = 1; attempt <= MaxLockStabilizationAttempts; attempt++)
		{
			var unitsToLock = new[] { observedHomeUnitId, command.TargetHomeUnitId };
			var requiresReacquisition = false;
			var nextObservedHomeUnitId = observedHomeUnitId;

			var attemptResult = await concurrencyService.ExecuteWithUnitLocksAsync(
				unitsToLock,
				async ct =>
				{
					// Fase 2: Leitura rastreada exclusivamente dentro do lock
					var member = await memberRepository.GetByIdIncludingInactiveAsync(command.MemberId, ct);
					if (member is null)
						return Result<MemberHomeUnitTransferDto>.Failure("Member.NotFound", "Membro não encontrado.");

					if (member.HomeUnitId != observedHomeUnitId)
					{
						requiresReacquisition = true;
						nextObservedHomeUnitId = member.HomeUnitId;
						return Result<MemberHomeUnitTransferDto>.Failure("Member.TransferConflict", "A unidade atual do membro foi alterada concorrentemente.");
					}

					if (!member.Active)
						return Result<MemberHomeUnitTransferDto>.Failure("Member.TransferConflict", "Não é possível transferir um membro inativo.");

					var targetUnit = await academyUnitRepository.GetByIdIncludingInactiveAsync(command.TargetHomeUnitId, ct);
					if (targetUnit is null)
						return Result<MemberHomeUnitTransferDto>.Failure("AcademyUnit.NotFound", "Unidade de destino não encontrada.");

					if (!targetUnit.Active)
						return Result<MemberHomeUnitTransferDto>.Failure("AcademyUnit.Inactive", "Não é possível transferir o membro para uma unidade inativa.");

					var ongoingEnrollment = await enrollmentRepository.GetOngoingWithInstallmentsByMemberIdAsync(member.Id, ct);

					if (member.HomeUnitId == targetUnit.Id &&
						(ongoingEnrollment is null || ongoingEnrollment.HomeUnitId == targetUnit.Id))
					{
						return Result<MemberHomeUnitTransferDto>.Success(
							new MemberHomeUnitTransferDto(member.Id, member.HomeUnitId, targetUnit.Id, EnrollmentUpdated: false, Changed: false));
					}

					var currentUnit = await academyUnitRepository.GetByIdIncludingInactiveAsync(member.HomeUnitId, ct);
					if (currentUnit is null)
						return Result<MemberHomeUnitTransferDto>.Failure("AcademyUnit.NotFound", "Unidade de origem atual do membro não encontrada.");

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
						return Result<MemberHomeUnitTransferDto>.Failure("Member.TransferConflict", ex.Message);
					}

					if (!transferResult.Changed)
					{
						return Result<MemberHomeUnitTransferDto>.Success(
							new MemberHomeUnitTransferDto(
								member.Id,
								transferResult.PreviousHomeUnitId,
								transferResult.NewHomeUnitId,
								transferResult.EnrollmentUpdated,
								Changed: false));
					}

					memberRepository.Update(member);
					if (transferResult.EnrollmentUpdated && ongoingEnrollment is not null)
						enrollmentRepository.Update(ongoingEnrollment);

					await timelineService.AddMemberHomeUnitTransferredAsync(
						member.Id,
						transferResult.PreviousHomeUnitId,
						transferResult.NewHomeUnitId,
						command.PerformedByUserId,
						ct);

					await unitOfWork.SaveChangesAsync(ct);

					return Result<MemberHomeUnitTransferDto>.Success(
						new MemberHomeUnitTransferDto(
							member.Id,
							transferResult.PreviousHomeUnitId,
							transferResult.NewHomeUnitId,
							transferResult.EnrollmentUpdated,
							Changed: true));
				},
				cancellationToken);

			if (!requiresReacquisition)
				return attemptResult;

			observedHomeUnitId = nextObservedHomeUnitId;
		}

		return Result<MemberHomeUnitTransferDto>.Failure(
			"Member.TransferConflict",
			"Não foi possível estabilizar a transferência devido a operações simultâneas. Tente novamente.");
	}
}
