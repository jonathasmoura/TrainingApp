using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Plans;

public sealed class UpdatePlanHandler(IPlanRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<UpdatePlanCommand, Result<PlanDto>>
{
	public async Task<Result<PlanDto>> Handle(UpdatePlanCommand command, CancellationToken cancellationToken)
	{
		var plan = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (plan is null) return Result<PlanDto>.Failure("Plan.NotFound", "Plan not found.");
		var name = command.Name.Trim();
		if (await repository.ExistsByNameAsync(name, command.Id, cancellationToken)) return Result<PlanDto>.Failure("Plan.DuplicateName", "A plan with this name already exists.");
		plan.Update(name, command.MonthlyBaseAmount, command.EnrollmentFee, command.DurationMonths, command.DaysPerWeek);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result<PlanDto>.Success(ToDto(plan));
	}

	private static PlanDto ToDto(TraininApp.Domain.Entities.Plan plan) => new(plan.Id, plan.Name, plan.MonthlyBaseAmount, plan.EnrollmentFee, plan.DurationMonths, plan.DaysPerWeek, plan.Active);
}
