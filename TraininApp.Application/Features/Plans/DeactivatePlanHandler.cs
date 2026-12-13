using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Plans;

public sealed class DeactivatePlanHandler(IPlanRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<DeactivatePlanCommand, Result>
{
	public async Task<Result> Handle(DeactivatePlanCommand command, CancellationToken cancellationToken)
	{
		var plan = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (plan is null) return Result.Failure("Plan.NotFound", "Plan not found.");
		plan.Deactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
