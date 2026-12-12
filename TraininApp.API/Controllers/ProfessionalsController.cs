using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Professionals;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Features.Professionals;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/professionals")]
[ApiExplorerSettings(GroupName = "professionals")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class ProfessionalsController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.AnyRole)]
	[EndpointSummary("Listar profissionais")]
	[EndpointDescription("Retorna a lista de profissionais cadastrados.")]
	public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? active = null, [FromQuery] EProfessionalStatus? status = null, [FromQuery] string? specialty = null, [FromQuery] string? search = null, CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(new ListProfessionalsQuery(page, pageSize, active, status, specialty, search), cancellationToken);
		return Ok(new PagedResponse<ProfessionalResponse>(result.Items.Select(ToResponse).ToList(), result.Page, result.PageSize, result.TotalItems));
	}

	[HttpGet("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AnyRole)]
	[EndpointSummary("Obter profissional")]
	public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Query(new GetProfessionalByIdQuery(id), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : ProfessionalError(result.Error!);
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Criar profissional")]
	public async Task<IActionResult> Create(CreateProfessionalRequest request, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new CreateProfessionalCommand(request.UserName, request.Email, request.MobilePhone, request.Password, request.Name, request.TaxId, request.LicenseNumber, request.LicenseExpirationDate, request.Specialty), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : ProfessionalError(result.Error!);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Atualizar profissional")]
	[EndpointDescription("Atualiza os dados de um profissional existente.")]
	public async Task<IActionResult> Update(Guid id, UpdateProfessionalRequest request, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new UpdateProfessionalCommand(id, request.Name, request.LicenseExpirationDate, request.Status, request.Specialty), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : ProfessionalError(result.Error!);
	}

	[HttpPatch("{id:guid}/activate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new ActivateProfessionalCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : ProfessionalError(result.Error!);
	}

	[HttpPatch("{id:guid}/deactivate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeactivateProfessionalCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : ProfessionalError(result.Error!);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Excluir profissional")]
	[EndpointDescription("Exclui um profissional cadastrado.")]
	public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeleteProfessionalCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : ProfessionalError(result.Error!);
	}

	private static ProfessionalResponse ToResponse(TraininApp.Application.Dtos.ProfessionalDto professional) => new(professional.Id, professional.UserId, professional.Name, professional.TaxId, professional.LicenseNumber, professional.LicenseExpirationDate, professional.Specialty, professional.Status, professional.Active);

	private IActionResult ProfessionalError(Error error) => error.Code switch
	{
		"Professional.NotFound" => NotFound(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status404NotFound }),
		"Professional.DuplicateTaxId" or "Professional.DuplicateLicenseNumber" or "Professional.HasActiveWorkoutPlans" => Conflict(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status409Conflict }),
		_ => BadRequest(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status400BadRequest })
	};
}
