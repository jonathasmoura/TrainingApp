using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Reports;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Reports;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/reports")]
[ApiExplorerSettings(GroupName = "reports")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class ReportsController(
	IDispatcher dispatcher,
	IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpGet("network/summary")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Resumo executivo consolidado e ranking da rede")]
	[EndpointDescription("Consolida receitas liquidada, pendente e vencida, taxa de inadimplência, check-ins e ranking comparativo entre todas as unidades da rede ancorados na unidade histórica geradora.")]
	public async Task<IActionResult> GetNetworkSummary(
		[FromQuery] DateOnly? fromDate = null,
		[FromQuery] DateOnly? toDate = null,
		CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(
			new GetNetworkExecutiveReportQuery(fromDate, toDate),
			cancellationToken);

		return result.IsSuccess ? Ok(ToNetworkReportResponse(result.Value!)) : MapError(result.Error!);
	}

	[HttpGet("units/{unitId:guid}/summary")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Resumo executivo operacional e financeiro da unidade")]
	[EndpointDescription("Consolida matrículas ativas/trancadas, receitas liquidada, pendente e vencida e volume de check-ins da unidade no período.")]
	public async Task<IActionResult> GetUnitSummary(
		Guid unitId,
		[FromQuery] DateOnly? fromDate = null,
		[FromQuery] DateOnly? toDate = null,
		CancellationToken cancellationToken = default)
	{
		if (!await ownershipService.CanAccessUnitReportAsync(unitId, includeFinancials: true, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Query(
			new GetUnitExecutiveSummaryQuery(unitId, fromDate, toDate),
			cancellationToken);

		return result.IsSuccess ? Ok(ToSummaryResponse(result.Value!)) : MapError(result.Error!);
	}

	[HttpGet("units/{unitId:guid}/financials")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Relatório financeiro e de inadimplência da unidade")]
	[EndpointDescription("Consolida receitas realizadas por método de pagamento, multas rescisórias, valores a vencer e parcelas vencidas ancoradas na unidade geradora.")]
	public async Task<IActionResult> GetUnitFinancials(
		Guid unitId,
		[FromQuery] DateOnly? fromDate = null,
		[FromQuery] DateOnly? toDate = null,
		CancellationToken cancellationToken = default)
	{
		if (!await ownershipService.CanAccessUnitReportAsync(unitId, includeFinancials: true, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Query(
			new GetUnitFinancialReportQuery(unitId, fromDate, toDate),
			cancellationToken);

		return result.IsSuccess ? Ok(ToFinancialResponse(result.Value!)) : MapError(result.Error!);
	}

	[HttpGet("units/{unitId:guid}/operations")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Relatório operacional, frequência e transferências da unidade")]
	[EndpointDescription("Consolida carteira vinculada, frequência diária de check-ins e histórico de transferências de entrada e saída da unidade.")]
	public async Task<IActionResult> GetUnitOperations(
		Guid unitId,
		[FromQuery] DateOnly? fromDate = null,
		[FromQuery] DateOnly? toDate = null,
		CancellationToken cancellationToken = default)
	{
		if (!await ownershipService.CanAccessUnitReportAsync(unitId, includeFinancials: false, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Query(
			new GetUnitOperationalReportQuery(unitId, fromDate, toDate),
			cancellationToken);

		return result.IsSuccess ? Ok(ToOperationalResponse(result.Value!)) : MapError(result.Error!);
	}
	private static NetworkExecutiveReportResponse ToNetworkReportResponse(NetworkExecutiveReportDto dto) => new(
	dto.FromDate,
	dto.ToDate,
	dto.TotalUnitsCount,
	dto.ActiveUnitsCount,
	dto.TotalSettledRevenue,
	dto.TotalPendingRevenue,
	dto.TotalOverdueRevenue,
	dto.NetworkDelinquencyRatePercentage,
	dto.TotalCheckInsCount,
	dto.TotalUniqueMembersCheckedInCount,
	dto.UnitsRanking
		.Select(u => new NetworkUnitRankingItemResponse(
			u.Rank,
			u.UnitId,
			u.UnitCode,
			u.UnitName,
			u.IsActive,
			u.SettledRevenue,
			u.PendingRevenue,
			u.OverdueRevenue,
			u.DelinquencyRatePercentage,
			u.RevenueSharePercentage,
			u.CheckInsCount,
			u.UniqueMembersCheckedInCount))
		.ToList());

	private static UnitExecutiveSummaryResponse ToSummaryResponse(UnitExecutiveSummaryDto dto) => new(
		dto.UnitId,
		dto.FromDate,
		dto.ToDate,
		dto.ActiveEnrollmentsCount,
		dto.FrozenEnrollmentsCount,
		dto.SettledRevenue,
		dto.PendingRevenue,
		dto.OverdueRevenue,
		dto.CheckInsCount);

	private static UnitFinancialReportResponse ToFinancialResponse(UnitFinancialReportDto dto) => new(
		dto.UnitId,
		dto.UnitName,
		dto.FromDate,
		dto.ToDate,
		dto.TotalSettledRevenue,
		dto.RegularSettledRevenue,
		dto.CancellationFeeSettledRevenue,
		dto.SettledInstallmentsCount,
		dto.TotalPendingRevenue,
		dto.PendingInstallmentsCount,
		dto.TotalOverdueRevenue,
		dto.OverdueInstallmentsCount,
		dto.DelinquencyRatePercentage,
		dto.SettledByPaymentMethod
			.Select(m => new PaymentMethodBreakdownResponse(m.PaymentMethod, m.InstallmentsCount, m.TotalAmount))
			.ToList(),
		dto.OverdueInstallments
			.Select(o => new UnitOverdueInstallmentResponse(
				o.InstallmentId,
				o.EnrollmentId,
				o.MemberId,
				o.MemberName,
				o.InstallmentNumber,
				o.DueDate,
				o.DaysOverdue,
				o.Amount,
				o.IsCancellationFee))
			.ToList());

	private static UnitOperationalReportResponse ToOperationalResponse(UnitOperationalReportDto dto) => new(
		dto.UnitId,
		dto.UnitName,
		dto.FromDate,
		dto.ToDate,
		dto.ActiveMembersCount,
		dto.ActiveEnrollmentsCount,
		dto.FrozenEnrollmentsCount,
		dto.TotalCheckInsCount,
		dto.UniqueMembersCheckedInCount,
		dto.AverageDailyCheckIns,
		dto.InboundTransfersCount,
		dto.OutboundTransfersCount,
		dto.DailyCheckIns
			.Select(d => new UnitDailyCheckInSummaryResponse(d.LocalDate, d.CheckInsCount, d.UniqueMembersCount))
			.ToList(),
		dto.Transfers
			.Select(t => new UnitTransferHistoryItemResponse(
				t.TimelineEntryId,
				t.MemberId,
				t.MemberName,
				t.Direction,
				t.CounterpartyUnitId,
				t.CounterpartyUnitName,
				t.OccurredAtUtc,
				t.LocalDate))
			.ToList());

	private IActionResult MapError(Error error)
	{
		var statusCode = error.Code switch
		{
			"unit_not_found" => StatusCodes.Status404NotFound,
			"invalid_date_range" => StatusCodes.Status400BadRequest,
			_ => StatusCodes.Status400BadRequest
		};

		return Problem(
			statusCode: statusCode,
			title: error.Code,
			detail: error.Message);
	}
}
