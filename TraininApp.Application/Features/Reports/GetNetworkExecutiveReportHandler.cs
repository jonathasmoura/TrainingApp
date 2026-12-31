using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Reports;

public sealed class GetNetworkExecutiveReportHandler(
	IUnitReportReadRepository reportReadRepository,
	TimeProvider timeProvider)
	: IQueryHandler<GetNetworkExecutiveReportQuery, Result<NetworkExecutiveReportDto>>
{
	public async Task<Result<NetworkExecutiveReportDto>> Handle(
		GetNetworkExecutiveReportQuery query,
		CancellationToken cancellationToken)
	{
		if (query.FromDate.HasValue != query.ToDate.HasValue)
			return Result<NetworkExecutiveReportDto>.Failure(
				"invalid_date_range",
				"As datas inicial e final do período devem ser informadas em conjunto.");

		if (query.FromDate.HasValue && query.ToDate.HasValue && query.FromDate.Value > query.ToDate.Value)
			return Result<NetworkExecutiveReportDto>.Failure(
				"invalid_date_range",
				"A data inicial não pode ser posterior à data final.");

		var referenceTimeZone = ResolveDefaultTimeZone();
		var todayLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), referenceTimeZone).DateTime);
		var fromDate = query.FromDate ?? new DateOnly(todayLocal.Year, todayLocal.Month, 1);
		var toDate = query.ToDate ?? todayLocal;

		var report = await reportReadRepository.GetNetworkExecutiveReportAsync(
			fromDate,
			toDate,
			cancellationToken);

		return Result<NetworkExecutiveReportDto>.Success(report);
	}

	private static TimeZoneInfo ResolveDefaultTimeZone()
	{
		try
		{
			return TimeZoneInfo.FindSystemTimeZoneById(AcademyUnit.DefaultTimeZoneId);
		}
		catch (TimeZoneNotFoundException)
		{
			return TimeZoneInfo.Utc;
		}
	}
}
