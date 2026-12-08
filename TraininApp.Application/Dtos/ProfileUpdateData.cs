namespace TraininApp.Application.DTOs;

public sealed record ProfileUpdateData(
	string? FirstName,
	string? LastName,
	string? MobilePhone,
	string? AlternatePhone,
	DateOnly? BirthDate,
	string? GuardianName,
	string? GuardianTaxId);
