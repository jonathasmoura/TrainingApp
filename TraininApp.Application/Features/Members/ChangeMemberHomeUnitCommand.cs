using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Members;

public sealed record ChangeMemberHomeUnitCommand(
	Guid MemberId,
	Guid TargetHomeUnitId,
	Guid? PerformedByUserId = null) : ICommand<Result<MemberHomeUnitTransferDto>>;
