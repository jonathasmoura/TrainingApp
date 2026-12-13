using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class ActivateMemberHandler(IMemberRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<ActivateMemberCommand, Result>
{
	public async Task<Result> Handle(ActivateMemberCommand command, CancellationToken cancellationToken)
	{
		var member = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (member is null) return Result.Failure("Member.NotFound", "Member not found.");
		member.Reactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
