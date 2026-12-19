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
[ApiExplorerSettings(GroupName = "units")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class UnitCheckInsController(
	IDispatcher dispatcher,
	IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpPost]
	[EndpointSummary("Registrar check-in na unidade")]
	[EndpointDescription("Valida elegibilidade da matrícula, escopo do plano e adimplência para registrar o check-in do membro na unidade.")]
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
		var result = await dispatcher.Query(new GetUnitCheckInsQuery(unitId, memberId, page, pageSize), cancellationToken);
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
			"unit_not_found" => StatusCodes.Status404NotFound,
			"member_not_found" => StatusCodes.Status404NotFound,
			"plan_not_found" => StatusCodes.Status404NotFound,
			"duplicate_check_in" => StatusCodes.Status409Conflict,
			"enrollment_not_eligible" => StatusCodes.Status422UnprocessableEntity,
			"access_denied_by_rule" => StatusCodes.Status422UnprocessableEntity,
			_ => StatusCodes.Status400BadRequest
		};

		return Problem(
			statusCode: statusCode,
			title: error.Code,
			detail: error.Message);
	}
}