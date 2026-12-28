using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed record UpdateAcademyUnitCommand(
		Guid Id,
		string Code,
		string Name,
		string TaxId,
		string TimeZoneId,
		Guid? PerformedByUserId = null) : ICommand<Result<AcademyUnitDto>>;
}
