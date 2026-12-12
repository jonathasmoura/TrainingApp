namespace TraininApp.Application.Dtos;

public sealed record ProfessionalDto(Guid Id, Guid UserId, string Name, string TaxId, string LicenseNumber, DateOnly LicenseExpirationDate, string Specialty, string Status, bool Active);

