namespace TraininApp.Application.DTOs;

public sealed record UserProfileData(
	Guid Id,
	string UserName,
	string Email,
	string FirstName,
	string LastName,
	string MobilePhone,
	string? AlternatePhone,
	DateOnly BirthDate,
	string TaxId,
	string? GuardianName,
	string? GuardianTaxId,
	bool ParQSigned);
