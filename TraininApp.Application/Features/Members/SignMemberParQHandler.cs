using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class SignMemberParQHandler(
	IMemberRepository repository,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<SignMemberParQCommand, Result>
{
	public async Task<Result> Handle(SignMemberParQCommand command, CancellationToken cancellationToken)
	{
		var member = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (member is null) return Result.Failure("Member.NotFound", "Member not found.");

		member.SignParQ(timeProvider.GetUtcNow().UtcDateTime);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
