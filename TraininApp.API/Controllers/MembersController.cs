using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.API.Contracts.Members;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Members;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/members")]
[ApiExplorerSettings(GroupName = "members")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class MembersController(IDispatcher dispatcher, IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Listar membros")]
	[EndpointDescription("Retorna a lista de membros cadastrados.")]
	public async Task<IReadOnlyList<MemberResponse>> List(CancellationToken cancellationToken)
	{
		var members = await dispatcher.Query(new ListMembersQuery(), cancellationToken);
		return members.Select(ToResponse).ToList();
	}

	[HttpGet("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Obter membro")]
	[EndpointDescription("Retorna os dados de um membro específico pelo identificador.")]
	public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(id, User, cancellationToken)) return Forbid();

		var result = await dispatcher.Query(new GetMemberByIdQuery(id), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status404NotFound, title: result.Error?.Code);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Atualizar membro")]
	[EndpointDescription("Atualiza os dados de um membro existente.")]
	public async Task<IActionResult> Update(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(id, User, cancellationToken)) return Forbid();
		return StatusCode(StatusCodes.Status501NotImplemented);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Excluir membro")]
	[EndpointDescription("Exclui um membro cadastrado.")]
	public IActionResult Delete(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

	private static MemberResponse ToResponse(TraininApp.Application.Dtos.MemberDto member) =>
		new(member.Id, member.Name, member.TaxId, member.BirthDate, member.ParQSigned);
}
