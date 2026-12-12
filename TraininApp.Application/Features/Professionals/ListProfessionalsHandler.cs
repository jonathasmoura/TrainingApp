using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Professionals;

public sealed class ListProfessionalsHandler(IProfessionalRepository repository) : IQueryHandler<ListProfessionalsQuery, PagedResult<ProfessionalDto>>
{
	public async Task<PagedResult<ProfessionalDto>> Handle(ListProfessionalsQuery query, CancellationToken cancellationToken)
	{
		var result = await repository.ListPagedAsync(query.Page, query.PageSize, query.Active, query.Status, query.Specialty, query.Search, cancellationToken);
		return new PagedResult<ProfessionalDto>(result.Items.Select(CreateProfessionalHandler.ToDto).ToList(), result.Page, result.PageSize, result.TotalItems);
	}
}
