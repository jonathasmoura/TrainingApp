using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.AcademyUnits;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Extensions;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.AcademyUnits;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/academy-units")]
[ApiExplorerSettings(GroupName = "academy-units")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class AcademyUnitsController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Listar unidades")]
	[EndpointDescription("Retorna a lista paginada de unidades acadêmicas. Perfis não administrativos visualizam apenas unidades ativas.")]
	public async Task<IActionResult> List(
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		[FromQuery] bool? active = true,
		[FromQuery] string? search = null,
		CancellationToken cancellationToken = default)
	{
		var isAdmin = User.IsInRole(AppRoles.Admin);
		var result = await dispatcher.Query(
			new ListAcademyUnitsQuery(page, pageSize, isAdmin ? active : true, search, IncludeInactive: isAdmin),
			cancellationToken);

		return Ok(new PagedResponse<AcademyUnitResponse>(
			result.Items.Select(ToResponse).ToList(),
			result.Page,
			result.PageSize,
			result.TotalItems));
	}

	[HttpGet("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Obter unidade por ID")]
	[EndpointDescription("Retorna os detalhes de uma unidade acadêmica. Unidades inativas são visíveis apenas para administradores.")]
	public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
	{
		var isAdmin = User.IsInRole(AppRoles.Admin);
		var result = await dispatcher.Query(new GetAcademyUnitByIdQuery(id, IncludeInactive: isAdmin), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : AcademyUnitError(result.Error!);
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Criar unidade")]
	[EndpointDescription("Cadastra uma nova unidade acadêmica com fuso horário, horário de funcionamento e capacidade simultânea.")]
	public async Task<IActionResult> Create(CreateAcademyUnitRequest request, CancellationToken cancellationToken)
	{
		var actorUserId = User.TryGetUserId(out var userId) ? userId : (Guid?)null;
		var command = new CreateAcademyUnitCommand(
			request.Code,
			request.Name,
			request.TaxId,
			request.TimeZoneId,
			actorUserId,
			request.OpeningTime,
			request.ClosingTime,
			request.MaxSimultaneousCapacity,
			request.DefaultSessionDurationMinutes ?? AcademyUnit.DefaultDwellMinutes);
		var result = await dispatcher.Send(command, cancellationToken);

		if (!result.IsSuccess)
			return AcademyUnitError(result.Error!);

		var response = ToResponse(result.Value!);
		return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Atualizar unidade")]
	[EndpointDescription("Atualiza os dados cadastrais, fuso horário e parâmetros de governança operacional de uma unidade acadêmica.")]
	public async Task<IActionResult> Update(Guid id, UpdateAcademyUnitRequest request, CancellationToken cancellationToken)
	{
		var actorUserId = User.TryGetUserId(out var userId) ? userId : (Guid?)null;
		var command = new UpdateAcademyUnitCommand(
			id,
			request.Code,
			request.Name,
			request.TaxId,
			request.TimeZoneId,
			actorUserId,
			request.OpeningTime,
			request.ClosingTime,
			request.MaxSimultaneousCapacity,
			request.DefaultSessionDurationMinutes ?? AcademyUnit.DefaultDwellMinutes,
			ApplyOperationalGovernance: true);
		var result = await dispatcher.Send(command, cancellationToken);

		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : AcademyUnitError(result.Error!);
	}

	[HttpPatch("{id:guid}/activate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Ativar unidade")]
	[EndpointDescription("Reativa uma unidade acadêmica previamente desativada.")]
	public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
	{
		var actorUserId = User.TryGetUserId(out var userId) ? userId : (Guid?)null;
		var result = await dispatcher.Send(new ActivateAcademyUnitCommand(id, actorUserId), cancellationToken);
		return result.IsSuccess ? NoContent() : AcademyUnitError(result.Error!);
	}

	[HttpPatch("{id:guid}/deactivate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Desativar unidade")]
	[EndpointDescription("Desativa uma unidade acadêmica sem membros ou matrículas ativas vinculadas.")]
	public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
	{
		var actorUserId = User.TryGetUserId(out var userId) ? userId : (Guid?)null;
		var result = await dispatcher.Send(new DeactivateAcademyUnitCommand(id, actorUserId), cancellationToken);
		return result.IsSuccess ? NoContent() : AcademyUnitError(result.Error!);
	}

	private static AcademyUnitResponse ToResponse(AcademyUnitDto unit) =>
		new(
			unit.Id,
			unit.Code,
			unit.Name,
			unit.TaxId,
			unit.TimeZoneId,
			unit.Active,
			unit.CreatedAt,
			unit.UpdatedAt,
			unit.OpeningTime,
			unit.ClosingTime,
			unit.MaxSimultaneousCapacity,
			unit.DefaultSessionDurationMinutes);

	private IActionResult AcademyUnitError(Error error) => error.Code switch
	{
		"AcademyUnit.NotFound" => NotFound(new ProblemDetails
		{
			Title = error.Code,
			Detail = error.Message,
			Status = StatusCodes.Status404NotFound
		}),
		"AcademyUnit.DuplicateCode"
		or "AcademyUnit.DuplicateTaxId"
		or "AcademyUnit.CannotDeactivateHeadquarters"
		or "AcademyUnit.HasActiveDependencies" => Conflict(new ProblemDetails
		{
			Title = error.Code,
			Detail = error.Message,
			Status = StatusCodes.Status409Conflict
		}),
		_ => BadRequest(new ProblemDetails
		{
			Title = error.Code,
			Detail = error.Message,
			Status = StatusCodes.Status400BadRequest
		})
	};
}
