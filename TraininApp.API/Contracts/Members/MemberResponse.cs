namespace TraininApp.API.Contracts.Members;

public sealed record MemberResponse(
	Guid Id,
	Guid UserId,
	string Name,
	string TaxId,
	DateOnly BirthDate,
	string? GuardianName,
	string? GuardianTaxId,
	bool ParQSigned,
	bool Active,
	Guid HomeUnitId = default);
