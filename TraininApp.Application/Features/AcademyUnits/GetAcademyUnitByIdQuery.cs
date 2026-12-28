using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed record GetAcademyUnitByIdQuery(Guid Id, bool IncludeInactive = false) : IQuery<Result<AcademyUnitDto>>;
}
