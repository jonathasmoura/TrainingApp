using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Plans;

public sealed class ActivatePlanHandler(IPlanRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<ActivatePlanCommand, Result>
{
	public async Task<Result> Handle(ActivatePlanCommand command, CancellationToken cancellationToken)
	{
		var plan = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (plan is null) return Result.Failure("Plan.NotFound", "Plan not found.");
		plan.Reactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
