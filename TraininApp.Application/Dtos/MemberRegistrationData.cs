namespace TraininApp.Application.DTOs;

public sealed record MemberRegistrationData(
	string UserName,
	string Email,
	string MobilePhone,
	string Password,
	string Name,
	string TaxId,
	DateOnly BirthDate,
	string? GuardianName,
	string? GuardianTaxId,
	Guid? HomeUnitId = null);