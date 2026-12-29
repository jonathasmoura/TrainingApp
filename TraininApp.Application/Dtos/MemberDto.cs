namespace TraininApp.Application.Dtos;

public sealed record MemberDto(
	Guid Id,
	Guid UserId,
	string Name,
	string TaxId,
	DateOnly BirthDate,
	string? GuardianName,
	string? GuardianTaxId,
	bool ParQSigned,
	DateTime? ParQSignedAtUtc,
	DateOnly? ParQExpiresAtLocalDate,
	bool Active,
	Guid HomeUnitId = default);

