using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Reports
{
	public sealed record GetUnitOperationalReportQuery(
		Guid UnitId,
		DateOnly? FromDate,
		DateOnly? ToDate) : IQuery<Result<UnitOperationalReportDto>>;
}
