using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Professionals;

public sealed record CreateProfessionalRequest(string UserName, string Email, string MobilePhone, string Password, string Name, string TaxId, string LicenseNumber, DateOnly LicenseExpirationDate, string Specialty);
