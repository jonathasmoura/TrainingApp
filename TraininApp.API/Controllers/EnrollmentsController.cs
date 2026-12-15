using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Enrollments;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/enrollments")]
[ApiExplorerSettings(GroupName = "enrollments")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class EnrollmentsController(
	IDispatcher dispatcher,
	IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Contratar plano (criar matrícula)")]
	[EndpointDescription("Cria uma matrícula ativa e gera automaticamente as parcelas do plano contratado.")]
	public async Task<IActionResult> Create(CreateEnrollmentRequest request, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessMemberAsync(request.MemberId, User, cancellationToken))
			return Forbid();

		var command = new CreateEnrollmentCommand(request.MemberId, request.PlanId, request.HomeUnitId, request.StartDate);
		var result = await dispatcher.Send(command, cancellationToken);

		if (!result.IsSuccess)
			return EnrollmentError(result.Error!);

		var response = ToResponse(result.Value!);
		return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
	}

	[HttpGet("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Consultar matrícula por ID")]
	[EndpointDescription("Retorna os detalhes da matrícula e suas parcelas.")]
	public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Query(new GetEnrollmentByIdQuery(id), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : EnrollmentError(result.Error!);
	}

	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Listar matrículas")]
	[EndpointDescription("Retorna a listagem paginada de matrículas.")]
	public async Task<IActionResult> List(
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		[FromQuery] Guid? memberId = null,
		[FromQuery] Guid? homeUnitId = null,
		[FromQuery] EEnrollmentStatus? status = null,
		CancellationToken cancellationToken = default)
	{
		var effectiveMemberId = memberId;

		if (User.IsInRole(AppRoles.Member))
		{
			var authenticatedMemberId = await ownershipService.GetCurrentMemberIdAsync(User, cancellationToken);
			if (authenticatedMemberId is null)
				return Forbid();

			if (effectiveMemberId.HasValue && effectiveMemberId.Value != authenticatedMemberId.Value)
				return Forbid();

			effectiveMemberId = authenticatedMemberId.Value;
		}

		var result = await dispatcher.Query(
			new ListEnrollmentsQuery(page, pageSize, effectiveMemberId, homeUnitId, status),
			cancellationToken);

		return Ok(new PagedResponse<EnrollmentSummaryResponse>(
			result.Items.Select(ToSummaryResponse).ToList(),
			result.Page,
			result.PageSize,
			result.TotalItems));
	}

	[HttpPost("{id:guid}/switch-plan")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Trocar plano da matrícula (Upgrade/Downgrade)")]
	[EndpointDescription("Encerra a matrícula ativa atual, cancela parcelas pendentes futuras e gera uma nova matrícula com o plano escolhido.")]
	public async Task<IActionResult> SwitchPlan(
		Guid id,
		[FromBody] SwitchPlanRequest request,
		CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken))
			return Forbid();

		var command = new SwitchPlanCommand(id, request.NewPlanId, request.StartDate, request.WaiveEnrollmentFee);
		var result = await dispatcher.Send(command, cancellationToken);

		if (!result.IsSuccess)
			return EnrollmentError(result.Error!);

		var response = ToResponse(result.Value!);
		return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
	}

	[HttpPatch("{id:guid}/freeze")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Trancar matrícula")]
	[EndpointDescription("Altera o status de uma matrícula ativa para trancada na data local da unidade.")]
	public async Task<IActionResult> Freeze(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Send(new FreezeEnrollmentCommand(id), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : EnrollmentError(result.Error!);
	}

	[HttpPatch("{id:guid}/unfreeze")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Destrancar matrícula")]
	[EndpointDescription("Reativa uma matrícula trancada e posterga o vencimento das parcelas futuras e a data final pelos dias trancados.")]
	public async Task<IActionResult> Unfreeze(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Send(new UnfreezeEnrollmentCommand(id), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : EnrollmentError(result.Error!);
	}

	[HttpPost("{id:guid}/cancel")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Cancelar matrícula")]
	[EndpointDescription("Cancela uma matrícula ativa ou trancada, cancela parcelas pendentes e gera multa rescisória caso esteja dentro do período de fidelidade.")]
	public async Task<IActionResult> Cancel(
		Guid id,
		[FromBody] CancelEnrollmentRequest? request,
		CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessEnrollmentAsync(id, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Send(new CancelEnrollmentCommand(id, request?.Reason), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : EnrollmentError(result.Error!);
	}

	private static EnrollmentResponse ToResponse(EnrollmentDto dto) => new(
		dto.Id,
		dto.MemberId,
		dto.MemberName,
		dto.PlanId,
		dto.PlanName,
		dto.HomeUnitId,
		dto.HomeUnitName,
		dto.StartDate,
		dto.EndDate,
		dto.AgreedMonthlyAmount,
		dto.Status,
		dto.Installments.Select(i => new InstallmentResponse(
			i.Id,
			i.UnitId,
			i.InstallmentNumber,
			i.DueDate,
			i.Amount,
			i.IsCancellationFee,
			i.PaymentDate,
			i.PaymentMethod,
			i.Status)).ToList());

	private static EnrollmentSummaryResponse ToSummaryResponse(EnrollmentSummaryDto dto) => new(
		dto.Id,
		dto.MemberId,
		dto.MemberName,
		dto.PlanId,
		dto.PlanName,
		dto.HomeUnitId,
		dto.HomeUnitName,
		dto.StartDate,
		dto.EndDate,
		dto.AgreedMonthlyAmount,
		dto.Status,
		dto.TotalInstallments,
		dto.PaidInstallments);

	private IActionResult EnrollmentError(Error error) => error.Code switch
	{
		"Member.NotFound" or "Plan.NotFound" or "AcademyUnit.NotFound" or "Enrollment.NotFound"
			=> NotFound(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status404NotFound }),
		"Enrollment.BusinessRuleViolation" or "Enrollment.AlreadyActive" or "Enrollment.ConcurrencyConflict"
			=> Conflict(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status409Conflict }),
		_ => BadRequest(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status400BadRequest })
	};
}
