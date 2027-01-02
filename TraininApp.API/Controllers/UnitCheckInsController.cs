using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using TraininApp.API.Contracts.UnitCheckIns;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Features.UnitCheckIns;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/units/{unitId:guid}/check-ins")]
[ApiExplorerSettings(GroupName = "academy-units")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class UnitCheckInsController(
	IDispatcher dispatcher,
	IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpPost]
	[EndpointSummary("Registrar check-in na unidade")]
	[EndpointDescription("Valida elegibilidade da matrícula, escopo do plano, adimplência, horário de funcionamento e capacidade simultânea da unidade.")]
	public async Task<IActionResult> Register(
		Guid unitId,
		[FromBody] RegisterUnitCheckInRequest request,
		CancellationToken cancellationToken)
	{
		if (request.MemberId == Guid.Empty)
			return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
			{
				[nameof(request.MemberId)] = ["O identificador do membro é obrigatório."]
			}));

		if (!await ownershipService.CanAccessMemberAsync(request.MemberId, User, cancellationToken))
			return Forbid();

		var authorizedByUserId = TryGetCurrentUserId();
		var command = new RegisterUnitCheckInCommand(unitId, request.MemberId, authorizedByUserId);

		var result = await dispatcher.Send(command, cancellationToken);
		if (!result.IsSuccess)
			return MapError(result.Error!);

		return StatusCode(StatusCodes.Status201Created, result.Value);
	}

	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Listar check-ins da unidade")]
	[EndpointDescription("Retorna o histórico paginado de check-ins realizados na unidade.")]
	public async Task<IActionResult> ListByUnit(
		Guid unitId,
		[FromQuery] Guid? memberId = null,
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(
			new GetUnitCheckInsQuery(unitId, LocalDate: null, MemberId: memberId, Page: page, PageSize: pageSize),
			cancellationToken);
		return Ok(result);
	}

	private Guid? TryGetCurrentUserId()
	{
		var raw = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
		return Guid.TryParse(raw, out var userId) ? userId : null;
	}

	private IActionResult MapError(Error error)
	{
		var statusCode = error.Code switch
		{
			"unit_not_found" or "member_not_found" or "plan_not_found" => StatusCodes.Status404NotFound,
			"duplicate_check_in" => StatusCodes.Status409Conflict,
			"member_not_eligible"
			or "member_parq_invalid"
			or "enrollment_not_eligible"
			or "access_denied_by_rule"
			or "unit_closed"
			or "unit_capacity_exceeded" => StatusCodes.Status422UnprocessableEntity,
			_ => StatusCodes.Status400BadRequest
		};

		return Problem(
			statusCode: statusCode,
			title: error.Code,
			detail: error.Message);
	}
}
