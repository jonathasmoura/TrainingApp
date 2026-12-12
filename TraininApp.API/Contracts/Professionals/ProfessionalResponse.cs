namespace TraininApp.API.Contracts.Professionals;

public sealed record ProfessionalResponse(Guid Id, Guid UserId, string Name, string TaxId, string LicenseNumber, DateOnly LicenseExpirationDate, string Specialty, string Status, bool Active);
