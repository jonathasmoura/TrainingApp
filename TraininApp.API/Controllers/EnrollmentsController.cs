using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.API.Contracts.Enrollments;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/enrollments")]
[ApiExplorerSettings(GroupName = "enrollments")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class EnrollmentsController(IDispatcher dispatcher, IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Criar matrícula")]
	[EndpointDescription("Matricula um membro em um plano de treinamento.")]
	public async Task<IActionResult> Create(CreateEnrollmentRequest request, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(request.MemberId, User, cancellationToken)) return Forbid();

		var command = new CreateEnrollmentCommand(request.MemberId, request.PlanId, request.StartDate);
		var result = await dispatcher.Send(command, cancellationToken);
		return result.IsSuccess ? Ok(new EnrollmentResponse(result.Value)) : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	[HttpPut("{id:guid}/switch-plan")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Alterar plano da matrícula")]
	[EndpointDescription("Altera o plano associado a uma matrícula existente.")]
	public async Task<IActionResult> SwitchPlan(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken)) return Forbid();
		return StatusCode(StatusCodes.Status501NotImplemented);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Cancelar matrícula")]
	[EndpointDescription("Cancela uma matrícula existente de um membro.")]
	public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken)) return Forbid();
		return StatusCode(StatusCodes.Status501NotImplemented);
	}
}
