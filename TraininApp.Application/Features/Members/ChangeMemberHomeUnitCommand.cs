using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Members;

public sealed record ChangeMemberHomeUnitCommand(
	Guid MemberId,
	Guid TargetHomeUnitId,
	Guid? PerformedByUserId = null) : ICommand<Result>;
