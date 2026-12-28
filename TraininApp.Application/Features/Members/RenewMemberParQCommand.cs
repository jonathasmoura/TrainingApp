using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Members;

public sealed record RenewMemberParQCommand(Guid MemberId, Guid? PerformedByUserId) : ICommand<Result>;