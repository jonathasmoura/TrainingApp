namespace TraininApp.API.Contracts.AcademyUnits;
public sealed record AcademyUnitResponse(
	Guid Id,
	string Code,
	string Name,
	string TaxId,
	string TimeZoneId,
	bool Active,
	DateTime CreatedAt,
	DateTime? UpdatedAt);
