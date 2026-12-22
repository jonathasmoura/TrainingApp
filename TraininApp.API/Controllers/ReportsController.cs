using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Installments;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Features.Reports;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/reports")]
[ApiExplorerSettings(GroupName = "reports")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class ReportsController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet("units/{unitId:guid}/summary")]
	[EndpointSummary("Resumo executivo operacional e financeiro da unidade")]
	[EndpointDescription("Consolida matrículas ativas/trancadas, receitas liquidada, pendente e vencida e volume de check-ins da unidade no período.")]
	public async Task<IActionResult> GetUnitSummary(
		Guid unitId,
		[FromQuery] DateOnly? fromDate = null,
		[FromQuery] DateOnly? toDate = null,
		CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(
			new GetUnitExecutiveSummaryQuery(unitId, fromDate, toDate),
			cancellationToken);

		if (!result.IsSuccess)
			return MapError(result.Error!);

		return Ok(result.Value);
	}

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