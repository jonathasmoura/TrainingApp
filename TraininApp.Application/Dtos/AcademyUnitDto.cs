using TraininApp.Domain.Entities;

namespace TraininApp.Application.Dtos;

public sealed record AcademyUnitDto(
	Guid Id,
	string Code,
	string Name,
	string TaxId,
	string TimeZoneId,
	bool Active,
	DateTime CreatedAt,
	DateTime? UpdatedAt,
	TimeOnly? OpeningTime = null,
	TimeOnly? ClosingTime = null,
	int? MaxSimultaneousCapacity = null,
	int DefaultSessionDurationMinutes = AcademyUnit.DefaultDwellMinutes);
