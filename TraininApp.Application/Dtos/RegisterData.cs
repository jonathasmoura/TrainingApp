namespace TraininApp.Application.DTOs;

public sealed record RegisterData(
	string UserName,
	string FirstName,
	string LastName,
	string Email,
	string MobilePhone,
	string? AlternatePhone,
	string Password,
	string TaxId,
	DateOnly BirthDate,
	string? GuardianName,
	string? GuardianTaxId);
