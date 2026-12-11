using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/professionals")]
[ApiExplorerSettings(GroupName = "professionals")]
[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
public sealed class ProfessionalsController : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.AnyRole)]
	[EndpointSummary("Listar profissionais")]
	[EndpointDescription("Retorna a lista de profissionais cadastrados.")]
	public IActionResult List() => StatusCode(StatusCodes.Status501NotImplemented);

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Atualizar profissional")]
	[EndpointDescription("Atualiza os dados de um profissional existente.")]
	public IActionResult Update(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Excluir profissional")]
	[EndpointDescription("Exclui um profissional cadastrado.")]
	public IActionResult Delete(Guid id) => StatusCode(StatusCodes.Status501NotImplemented);
}
