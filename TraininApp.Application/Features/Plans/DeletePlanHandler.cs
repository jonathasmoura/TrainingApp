using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Plans;

public sealed class DeletePlanHandler(IPlanRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<DeletePlanCommand, Result>
{
	public async Task<Result> Handle(DeletePlanCommand command, CancellationToken cancellationToken)
	{
		var plan = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (plan is null) return Result.Failure("Plan.NotFound", "Plan not found.");
		if (await repository.HasActiveEnrollmentsAsync(command.Id, cancellationToken)) return Result.Failure("Plan.HasActiveEnrollments", "The plan cannot be deleted because it has active enrollments.");
		repository.Remove(plan);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
