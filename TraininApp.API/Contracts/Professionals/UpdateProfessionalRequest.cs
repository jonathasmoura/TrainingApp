using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Professionals;

public sealed record UpdateProfessionalRequest(string Name, DateOnly LicenseExpirationDate, EProfessionalStatus Status, string Specialty);
