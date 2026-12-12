using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Members;

public sealed record DeactivateMemberCommand(Guid Id) : ICommand<Result>;
