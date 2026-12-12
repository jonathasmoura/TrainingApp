using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Professionals;

public sealed record UpdateProfessionalCommand(Guid Id, string Name, DateOnly LicenseExpirationDate, EProfessionalStatus Status, string Specialty) : ICommand<Result<ProfessionalDto>>;
