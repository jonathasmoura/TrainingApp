using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Plans;

public sealed class ListPlansHandler(IPlanRepository repository) : IQueryHandler<ListPlansQuery, PagedResult<PlanDto>>
{
	public async Task<PagedResult<PlanDto>> Handle(ListPlansQuery query, CancellationToken cancellationToken)
	{
		var result = await repository.ListPagedAsync(query.Page, query.PageSize, query.Active, query.Search, cancellationToken);
		return new PagedResult<PlanDto>(result.Items.Select(ToDto).ToList(), result.Page, result.PageSize, result.TotalItems);
	}

	private static PlanDto ToDto(TraininApp.Domain.Entities.Plan plan) => new(plan.Id, plan.Name, plan.MonthlyBaseAmount, plan.EnrollmentFee, plan.DurationMonths, plan.DaysPerWeek, plan.Active);
}
