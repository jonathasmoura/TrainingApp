using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Professionals;

public sealed record DeleteProfessionalCommand(Guid Id) : ICommand<Result>;
