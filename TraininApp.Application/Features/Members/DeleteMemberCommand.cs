using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Members;

public sealed record DeleteMemberCommand(Guid Id) : ICommand<Result>;
