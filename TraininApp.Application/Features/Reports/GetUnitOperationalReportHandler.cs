using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Reports
{
	public sealed class GetUnitOperationalReportHandler(
		IAcademyUnitRepository academyUnitRepository,
		IUnitReportReadRepository reportReadRepository,
		TimeProvider timeProvider)
		: IQueryHandler<GetUnitOperationalReportQuery, Result<UnitOperationalReportDto>>
	{
		public async Task<Result<UnitOperationalReportDto>> Handle(
			GetUnitOperationalReportQuery query,
			CancellationToken cancellationToken)
		{
			if (query.FromDate.HasValue != query.ToDate.HasValue)
				return Result<UnitOperationalReportDto>.Failure(
					"invalid_date_range",
					"As datas inicial e final do período devem ser informadas em conjunto.");

			if (query.FromDate.HasValue && query.ToDate.HasValue && query.FromDate.Value > query.ToDate.Value)
				return Result<UnitOperationalReportDto>.Failure(
					"invalid_date_range",
					"A data inicial não pode ser posterior à data final.");

			var unit = await academyUnitRepository.GetByIdIncludingInactiveAsync(query.UnitId, cancellationToken);
			if (unit is null)
				return Result<UnitOperationalReportDto>.Failure(
					"unit_not_found",
					"A unidade informada não foi encontrada.");

			var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());
			var fromDate = query.FromDate ?? new DateOnly(todayLocal.Year, todayLocal.Month, 1);
			var toDate = query.ToDate ?? todayLocal;

			var report = await reportReadRepository.GetUnitOperationalReportAsync(
				query.UnitId,
				fromDate,
				toDate,
				cancellationToken);

			if (report is null)
				return Result<UnitOperationalReportDto>.Failure(
					"unit_not_found",
					"A unidade informada não foi encontrada.");

			return Result<UnitOperationalReportDto>.Success(report);
		}
	}
}
