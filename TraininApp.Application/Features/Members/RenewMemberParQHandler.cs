using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class RenewMemberParQHandler(
	IMemberRepository repository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider)
	: ICommandHandler<RenewMemberParQCommand, Result>
{
	public async Task<Result> Handle(RenewMemberParQCommand command, CancellationToken cancellationToken)
	{
		var member = await repository.GetByIdAsync(command.MemberId, cancellationToken);
		if (member is null)
			return Result.Failure("Member.NotFound", "Member not found.");

		var utcNow = timeProvider.GetUtcNow().UtcDateTime;
		member.RenewParQ(utcNow);

		await timelineService.AddParQRenewedAsync(member.Id, member.UserId, command.PerformedByUserId, cancellationToken);
		await unitOfWork.SaveChangesAsync(cancellationToken);

		return Result.Success();
	}
}
