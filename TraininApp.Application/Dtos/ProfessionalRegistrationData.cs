namespace TraininApp.Application.DTOs;

public sealed record ProfessionalRegistrationData(
	string UserName,
	string Email,
	string MobilePhone,
	string Password,
	string Name,
	string TaxId,
	string LicenseNumber,
	DateOnly LicenseExpirationDate,
	string Specialty);
