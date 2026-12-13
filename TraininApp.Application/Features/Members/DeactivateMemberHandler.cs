using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class DeactivateMemberHandler(IMemberRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<DeactivateMemberCommand, Result>
{
	public async Task<Result> Handle(DeactivateMemberCommand command, CancellationToken cancellationToken)
	{
		var member = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (member is null) return Result.Failure("Member.NotFound", "Member not found.");
		member.Deactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
