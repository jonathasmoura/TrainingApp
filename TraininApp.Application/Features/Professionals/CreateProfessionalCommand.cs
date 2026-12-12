using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Professionals;

public sealed record CreateProfessionalCommand(string UserName, string Email, string MobilePhone, string Password, string Name, string TaxId, string LicenseNumber, DateOnly LicenseExpirationDate, string Specialty) : ICommand<Result<ProfessionalDto>>;
