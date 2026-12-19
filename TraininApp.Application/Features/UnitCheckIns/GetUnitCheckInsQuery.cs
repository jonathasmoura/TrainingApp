using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.UnitCheckIns;
public sealed record GetUnitCheckInsQuery(
	Guid UnitId,
	DateOnly? LocalDate = null,
	Guid? MemberId = null,
	int Page = 1,
	int PageSize = 20) : IQuery<PagedResult<UnitCheckInDto>>;
