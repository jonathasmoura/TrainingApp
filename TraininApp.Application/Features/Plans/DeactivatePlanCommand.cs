using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Plans;

public sealed record DeactivatePlanCommand(Guid Id) : ICommand<Result>;
