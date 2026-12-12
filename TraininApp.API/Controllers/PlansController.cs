using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Plans;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Plans;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/plans")]
[ApiExplorerSettings(GroupName = "plans")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class PlansController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Listar planos")]
	[EndpointDescription("Retorna a lista de planos de treinamento cadastrados.")]
	public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? active = null, [FromQuery] string? search = null, CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(new ListPlansQuery(page, pageSize, active, search), cancellationToken);
		return Ok(new PagedResponse<PlanResponse>(result.Items.Select(ToResponse).ToList(), result.Page, result.PageSize, result.TotalItems));
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Criar plano")]
	[EndpointDescription("Cadastra um novo plano de treinamento.")]
	public async Task<IActionResult> Create(CreatePlanRequest request, CancellationToken cancellationToken)
	{
		var command = new CreatePlanCommand(request.Name, request.MonthlyBaseAmount, request.EnrollmentFee, request.DurationMonths, request.DaysPerWeek);
		var result = await dispatcher.Send(command, cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Atualizar plano")]
	[EndpointDescription("Atualiza os dados de um plano de treinamento existente.")]
	public async Task<IActionResult> Update(Guid id, UpdatePlanRequest request, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new UpdatePlanCommand(id, request.Name, request.MonthlyBaseAmount, request.EnrollmentFee, request.DurationMonths, request.DaysPerWeek), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : PlanError(result.Error!);
	}

	[HttpPatch("{id:guid}/activate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new ActivatePlanCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : PlanError(result.Error!);
	}

	[HttpPatch("{id:guid}/deactivate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeactivatePlanCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : PlanError(result.Error!);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Excluir plano")]
	[EndpointDescription("Exclui um plano de treinamento cadastrado.")]
	public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeletePlanCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : PlanError(result.Error!);
	}

	private static PlanResponse ToResponse(TraininApp.Application.Dtos.PlanDto plan) =>
		new(plan.Id, plan.Name, plan.MonthlyBaseAmount, plan.EnrollmentFee, plan.DurationMonths, plan.DaysPerWeek, plan.Active);

	private IActionResult PlanError(TraininApp.Application.Common.Error error) => error.Code switch
	{
		"Plan.NotFound" => NotFound(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status404NotFound }),
		"Plan.DuplicateName" or "Plan.HasActiveEnrollments" => Conflict(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status409Conflict }),
		_ => BadRequest(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status400BadRequest })
	};
}
