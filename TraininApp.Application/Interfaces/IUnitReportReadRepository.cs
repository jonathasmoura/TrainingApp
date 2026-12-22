using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Interfaces;

public interface IUnitReportReadRepository
{
	Task<UnitExecutiveSummaryDto?> GetUnitExecutiveSummaryAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default);
}

