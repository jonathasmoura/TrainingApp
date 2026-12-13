using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class DeleteMemberHandler(IMemberRepository repository, ISoftDeleteCascadeService cascadeService, IUnitOfWork unitOfWork) : ICommandHandler<DeleteMemberCommand, Result>
{
	public async Task<Result> Handle(DeleteMemberCommand command, CancellationToken cancellationToken)
	{
		var member = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (member is null) return Result.Failure("Member.NotFound", "Member not found.");
		if (await repository.HasActiveEnrollmentsOrPendingInstallmentsAsync(command.Id, cancellationToken)) return Result.Failure("Member.HasActiveEnrollments", "The member cannot be deleted because they have active enrollments or pending installments.");
		await cascadeService.CascadeMemberDeactivationAsync(member, cancellationToken);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}