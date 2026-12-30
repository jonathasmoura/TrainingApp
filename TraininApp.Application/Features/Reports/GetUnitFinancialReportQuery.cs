using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Reports
{
	public sealed record GetUnitFinancialReportQuery(
		Guid UnitId,
		DateOnly? FromDate,
		DateOnly? ToDate) : IQuery<Result<UnitFinancialReportDto>>;
}
