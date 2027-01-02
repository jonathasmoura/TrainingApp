using TraininApp.Application.Dtos;
using TraininApp.Application.DTOs;

namespace TraininApp.Application.Interfaces;

public interface IUnitReportReadRepository
{
	Task<UnitExecutiveSummaryDto?> GetUnitExecutiveSummaryAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default);

	Task<UnitFinancialReportDto?> GetUnitFinancialReportAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default);

	Task<UnitOperationalReportDto?> GetUnitOperationalReportAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default);

	Task<NetworkExecutiveReportDto> GetNetworkExecutiveReportAsync(
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default);
}
