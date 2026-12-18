using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.WorkoutPlans;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Features.WorkoutPlans;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/workout-plans")]
[ApiExplorerSettings(GroupName = "workout-plans")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class WorkoutPlansController(
	IDispatcher dispatcher,
	IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpGet("{id:guid}")]
	[EndpointSummary("Obter ficha de treino por ID")]
	public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessWorkoutPlanAsync(id, User, cancellationToken)) return Forbid();

		var result = await dispatcher.Query(new GetWorkoutPlanByIdQuery(id), cancellationToken);
		return result is null ? NotFound() : Ok(result);
	}

	[HttpGet("member/{memberId:guid}/active")]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Obter ficha ativa do membro")]
	[EndpointDescription("Retorna a ficha de treino ativa associada a um membro.")]
	public async Task<IActionResult> GetActiveByMember(Guid memberId, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(memberId, User, cancellationToken)) return Forbid();

		var result = await dispatcher.Query(new GetActiveWorkoutPlanByMemberQuery(memberId), cancellationToken);
		return result is null ? NotFound() : Ok(result);
	}

	[HttpGet("member/{memberId:guid}/history")]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Obter histórico de fichas de treino do membro")]
	[EndpointDescription("Retorna o histórico paginado de prescrições de treino do membro.")]
	public async Task<IActionResult> GetHistoryByMember(
		Guid memberId,
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 10,
		CancellationToken cancellationToken = default)
	{
		if (!await ownershipService.CanAccessMemberAsync(memberId, User, cancellationToken)) return Forbid();

		var result = await dispatcher.Query(new GetWorkoutPlanHistoryByMemberQuery(memberId, page, pageSize), cancellationToken);
		return Ok(result);
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Criar ficha de treino")]
	[EndpointDescription("Cadastra uma nova ficha de treino para um membro e substitui eventual ficha ativa anterior.")]
	public async Task<IActionResult> Create([FromBody] CreateWorkoutPlanRequest request, CancellationToken cancellationToken)
	{
		var effectiveProfessionalId = request.ProfessionalId;
		if (!User.IsInRole(AppRoles.Admin))
		{
			var currentProfessionalId = await ownershipService.GetCurrentProfessionalIdAsync(User, cancellationToken);
			if (currentProfessionalId is null)
				return Forbid();

			if (effectiveProfessionalId != Guid.Empty && effectiveProfessionalId != currentProfessionalId.Value)
				return Forbid();

			effectiveProfessionalId = currentProfessionalId.Value;
		}

		var command = new CreateWorkoutPlanCommand(
			request.MemberId,
			effectiveProfessionalId,
			request.Goal,
			request.Notes,
			request.StartDate,
			request.ExpirationDate,
			request.Items.Select(i => new WorkoutItemCommand(
				i.ExerciseId,
				i.Split,
				i.Order,
				i.Sets,
				i.Repetitions,
				i.Weight,
				i.RestSeconds,
				i.Notes)).ToList());

		var result = await dispatcher.Send(command, cancellationToken);
		if (!result.IsSuccess)
			return MapError(result.Error!);

		return CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, result.Value);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Atualizar ficha de treino")]
	[EndpointDescription("Atualiza uma ficha de treino ativa existente.")]
	public async Task<IActionResult> Update(Guid id, [FromBody] UpdateWorkoutPlanRequest request, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessWorkoutPlanAsync(id, User, cancellationToken)) return Forbid();

		var command = new UpdateWorkoutPlanCommand(
			id,
			request.Goal,
			request.Notes,
			request.StartDate,
			request.ExpirationDate,
			request.Items.Select(i => new WorkoutItemCommand(
				i.ExerciseId,
				i.Split,
				i.Order,
				i.Sets,
				i.Repetitions,
				i.Weight,
				i.RestSeconds,
				i.Notes)).ToList());

		var result = await dispatcher.Send(command, cancellationToken);
		if (!result.IsSuccess)
			return MapError(result.Error!);

		return Ok(result.Value);
	}

	[HttpPost("{id:guid}/close")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Encerrar ficha de treino")]
	[EndpointDescription("Encerra manualmente uma ficha de treino ativa.")]
	public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessWorkoutPlanAsync(id, User, cancellationToken)) return Forbid();

		var result = await dispatcher.Send(new CloseWorkoutPlanCommand(id), cancellationToken);
		if (!result.IsSuccess)
			return MapError(result.Error!);

		return NoContent();
	}

	private IActionResult MapError(Error error)
	{
		var statusCode = error.Code switch
		{
			"workout_plan_not_found" => StatusCodes.Status404NotFound,
			"member_not_found" => StatusCodes.Status404NotFound,
			"professional_not_found" => StatusCodes.Status404NotFound,
			"exercise_not_found" => StatusCodes.Status422UnprocessableEntity,
			"member_not_eligible" => StatusCodes.Status422UnprocessableEntity,
			"prescription_not_allowed" => StatusCodes.Status422UnprocessableEntity,
			"concurrency_conflict" => StatusCodes.Status409Conflict,
			"domain_rule_violation" => StatusCodes.Status409Conflict,
			_ => StatusCodes.Status400BadRequest
		};

		return Problem(
			statusCode: statusCode,
			title: error.Code,
			detail: error.Message);
	}
}
