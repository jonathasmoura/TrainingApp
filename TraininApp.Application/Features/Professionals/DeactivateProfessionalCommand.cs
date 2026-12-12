using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Professionals;

public sealed record DeactivateProfessionalCommand(Guid Id) : ICommand<Result>;
