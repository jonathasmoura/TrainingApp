using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.UnitCheckIns
{
	public sealed record RegisterUnitCheckInCommand(
		Guid UnitId,
		Guid MemberId,
		Guid? AuthorizedByUserId,
		int GracePeriodDays = 0) : ICommand<Result<UnitCheckInDto>>;
}
