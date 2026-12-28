using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed record DeactivateAcademyUnitCommand(Guid Id, Guid? PerformedByUserId = null) : ICommand<Result>;
}
