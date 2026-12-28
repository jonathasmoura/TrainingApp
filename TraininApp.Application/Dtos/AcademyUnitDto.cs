using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record AcademyUnitDto(
	Guid Id,
	string Code,
	string Name,
	string TaxId,
	string TimeZoneId,
	bool Active,
	DateTime CreatedAt,
	DateTime? UpdatedAt);

