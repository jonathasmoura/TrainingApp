using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/workout-plans")]
[ApiExplorerSettings(GroupName = "workout-plans")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class WorkoutPlansController(IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpGet("member/{memberId:guid}/active")]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Obter ficha ativa do membro")]
	[EndpointDescription("Retorna a ficha de treino ativa associada a um membro.")]
	public async Task<IActionResult> GetActiveByMember(Guid memberId, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(memberId, User, cancellationToken)) return Forbid();
		return StatusCode(StatusCodes.Status501NotImplemented);
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Criar ficha de treino")]
	[EndpointDescription("Cadastra uma nova ficha de treino para um membro.")]
	public IActionResult Create() => StatusCode(StatusCodes.Status501NotImplemented);

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Atualizar ficha de treino")]
	[EndpointDescription("Atualiza uma ficha de treino existente.")]
	public async Task<IActionResult> Update(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessWorkoutPlanAsync(id, User, cancellationToken)) return Forbid();
		return StatusCode(StatusCodes.Status501NotImplemented);
	}
}
