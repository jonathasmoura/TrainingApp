using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits;

public sealed record UpdateAcademyUnitCommand(
	Guid Id,
	string Code,
	string Name,
	string TaxId,
	string TimeZoneId,
	Guid? PerformedByUserId = null,
	TimeOnly? OpeningTime = null,
	TimeOnly? ClosingTime = null,
	int? MaxSimultaneousCapacity = null,
	int DefaultSessionDurationMinutes = AcademyUnit.DefaultDwellMinutes,
	bool ApplyOperationalGovernance = false) : ICommand<Result<AcademyUnitDto>>;
