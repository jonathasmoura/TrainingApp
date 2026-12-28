using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed record ListAcademyUnitsQuery(
		int Page = 1,
		int PageSize = 20,
		bool? Active = true,
		string? Search = null,
		bool IncludeInactive = false) : IQuery<PagedResult<AcademyUnitDto>>;
}
