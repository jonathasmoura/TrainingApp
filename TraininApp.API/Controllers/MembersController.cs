using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Members;
using TraininApp.API.Extensions;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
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
	public async Task<IActionResult> List(
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		[FromQuery] bool? active = null,
		[FromQuery] bool? parQSigned = null,
		[FromQuery] string? search = null,
		[FromQuery] Guid? homeUnitId = null,
		CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(new ListMembersQuery(page, pageSize, active, parQSigned, search, homeUnitId), cancellationToken);
		return Ok(new PagedResponse<MemberResponse>(result.Items.Select(ToResponse).ToList(), result.Page, result.PageSize, result.TotalItems));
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

	[HttpGet("{memberId:guid}/check-ins")]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Listar histórico de check-ins do membro")]
	[EndpointDescription("Retorna o histórico paginado de frequência do membro com filtro opcional por intervalo UTC e isolamento Anti-IDOR.")]
	public async Task<IActionResult> GetCheckIns(
		Guid memberId,
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		[FromQuery] DateTimeOffset? fromUtc = null,
		[FromQuery] DateTimeOffset? toUtc = null,
		CancellationToken cancellationToken = default)
	{
		if (!await ownershipService.CanAccessMemberAsync(memberId, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Query(
			new GetMemberCheckInsQuery(memberId, fromUtc, toUtc, page, pageSize),
			cancellationToken);

		if (!result.IsSuccess)
			return MemberError(result.Error!);

		var paged = result.Value!;
		var responseItems = paged.Items
			.Select(c => new MemberCheckInResponse(
				c.Id,
				c.MemberId,
				c.UnitId,
				c.UnitName,
				c.EnrollmentId,
				c.LocalDate,
				c.CheckedInAtUtc,
				c.AuthorizedByUserId))
			.ToList();

		return Ok(new PagedResponse<MemberCheckInResponse>(
			responseItems,
			paged.Page,
			paged.PageSize,
			paged.TotalItems));
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Criar membro")]
	public async Task<IActionResult> Create(CreateMemberRequest request, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(
			new CreateMemberCommand(
				request.UserName,
				request.Email,
				request.MobilePhone,
				request.Password,
				request.Name,
				request.TaxId,
				request.BirthDate,
				request.GuardianName,
				request.GuardianTaxId,
				request.HomeUnitId),
			cancellationToken);

		return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, ToResponse(result.Value!)) : MemberError(result.Error!);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Atualizar membro")]
	[EndpointDescription("Atualiza os dados de um membro existente.")]
	public async Task<IActionResult> Update(Guid id, UpdateMemberRequest request, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(id, User, cancellationToken)) return Forbid();
		var result = await dispatcher.Send(new UpdateMemberCommand(id, request.Name, request.TaxId, request.BirthDate, request.GuardianName, request.GuardianTaxId, request.ParQSigned), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : MemberError(result.Error!);
	}

	[HttpPatch("{id:guid}/sign-parq")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	public async Task<IActionResult> SignParQ(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(id, User, cancellationToken)) return Forbid();
		var result = await dispatcher.Send(new SignMemberParQCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : MemberError(result.Error!);
	}

	[HttpPatch("{memberId:guid}/home-unit")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Transferir unidade de origem do membro")]
	[EndpointDescription("Transfere a unidade de origem (HomeUnitId) do membro e de sua matrícula vigente elegível, preservando o histórico financeiro e registrando auditoria.")]
	public async Task<IActionResult> ChangeHomeUnit(
		Guid memberId,
		[FromBody] ChangeMemberHomeUnitRequest request,
		CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(memberId, User, cancellationToken))
			return Forbid();

		Guid? performedByUserId = User.TryGetUserId(out var actorUserId) ? actorUserId : null;
		var result = await dispatcher.Send(
			new ChangeMemberHomeUnitCommand(memberId, request.TargetHomeUnitId, performedByUserId),
			cancellationToken);

		if (!result.IsSuccess)
			return MemberError(result.Error!);

		var dto = result.Value!;
		return Ok(new ChangeMemberHomeUnitResponse(
			dto.MemberId,
			dto.PreviousHomeUnitId,
			dto.CurrentHomeUnitId,
			dto.EnrollmentUpdated,
			dto.Changed));
	}

	[HttpPost("{memberId:guid}/par-q/renew")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Renovar questionário PAR-Q do membro")]
	[EndpointDescription("Renova a validade anual (12 meses) do questionário PAR-Q do membro e registra evento na timeline de auditoria.")]
	public async Task<IActionResult> RenewParQ(Guid memberId, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(memberId, User, cancellationToken))
			return Forbid();

		Guid? performedByUserId = User.TryGetUserId(out var actorUserId) ? actorUserId : null;
		var result = await dispatcher.Send(new RenewMemberParQCommand(memberId, performedByUserId), cancellationToken);
		return result.IsSuccess ? NoContent() : MemberError(result.Error!);
	}

	[HttpPatch("{id:guid}/activate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new ActivateMemberCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : MemberError(result.Error!);
	}

	[HttpPatch("{id:guid}/deactivate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeactivateMemberCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : MemberError(result.Error!);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
	[EndpointSummary("Excluir membro")]
	[EndpointDescription("Exclui um membro cadastrado.")]
	public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeleteMemberCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : MemberError(result.Error!);
	}

	private static MemberResponse ToResponse(TraininApp.Application.Dtos.MemberDto member) =>
		new(member.Id, member.UserId, member.Name, member.TaxId, member.BirthDate, member.GuardianName, member.GuardianTaxId, member.ParQSigned, member.Active, member.HomeUnitId);

	private IActionResult MemberError(Error error) => error.Code switch
	{
		"Member.NotFound" or "AcademyUnit.NotFound"
			=> NotFound(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status404NotFound }),
		"Member.DuplicateTaxId" or "Member.HasActiveEnrollments" or "AcademyUnit.Inactive" or "Member.TransferConflict"
			=> Conflict(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status409Conflict }),
		_ => BadRequest(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status400BadRequest })
	};
}
