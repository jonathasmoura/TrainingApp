using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Installments;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/installments")]
[ApiExplorerSettings(GroupName = "installments")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class InstallmentsController(
	IDispatcher dispatcher,
	IResourceOwnershipService ownershipService) : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Listar parcelas")]
	[EndpointDescription("Retorna a listagem paginada de parcelas com filtros opcionais e isolamento Anti-IDOR.")]
	public async Task<IActionResult> List(
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		[FromQuery] Guid? enrollmentId = null,
		[FromQuery] Guid? memberId = null,
		[FromQuery] Guid? unitId = null,
		[FromQuery] EInstallmentStatus? status = null,
		[FromQuery] DateOnly? dueDateFrom = null,
		[FromQuery] DateOnly? dueDateTo = null,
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
			new ListInstallmentsQuery(page, pageSize, enrollmentId, effectiveMemberId, unitId, status, dueDateFrom, dueDateTo),
			cancellationToken);

		return Ok(new PagedResponse<InstallmentDetailResponse>(
			result.Items.Select(ToResponse).ToList(),
			result.Page,
			result.PageSize,
			result.TotalItems));
	}

	[HttpGet("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Consultar parcela por ID")]
	[EndpointDescription("Retorna os detalhes financeiros de uma parcela específica.")]
	public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
	{
		if (!await ownershipService.CanAccessInstallmentAsync(id, User, cancellationToken))
			return Forbid();

		var result = await dispatcher.Query(new GetInstallmentByIdQuery(id), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : InstallmentError(result.Error!);
	}

	[HttpPost("{id:guid}/settle")]
	[HttpPost("{id:guid}/settle-payment")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrMember)]
	[EndpointSummary("Liquidar parcela")]
	[EndpointDescription("Registra o pagamento de uma parcela com idempotência atômica, auditoria e notificação Outbox.")]
	public async Task<IActionResult> Settle(
		Guid id,
		[FromBody] SettleInstallmentRequest? request,
		[FromQuery] EPaymentMethod? paymentMethod,
		[FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
		CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
		{
			return Problem(
				detail: "Idempotency-Key é obrigatório e deve conter no máximo 128 caracteres.",
				statusCode: StatusCodes.Status400BadRequest,
				title: "InvalidIdempotencyKey");
		}

		var resolvedMethod = request?.PaymentMethod ?? paymentMethod;
		if (!resolvedMethod.HasValue)
		{
			return Problem(
				detail: "O método de pagamento (paymentMethod) deve ser informado no corpo da requisição.",
				statusCode: StatusCodes.Status400BadRequest,
				title: "PaymentMethodRequired");
		}

		if (!await ownershipService.CanAccessInstallmentAsync(id, User, cancellationToken))
			return Forbid();

		var isMemberSelfService = User.IsInRole(AppRoles.Member) && !User.IsInRole(AppRoles.Admin);

		var result = await dispatcher.Send(
			new SettleInstallmentCommand(id, resolvedMethod.Value, idempotencyKey.Trim(), isMemberSelfService),
			cancellationToken);

		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : InstallmentError(result.Error!);
	}

	private static InstallmentDetailResponse ToResponse(InstallmentDetailDto dto) => new(
		dto.Id,
		dto.EnrollmentId,
		dto.MemberId,
		dto.MemberName,
		dto.PlanId,
		dto.PlanName,
		dto.UnitId,
		dto.UnitName,
		dto.InstallmentNumber,
		dto.DueDate,
		dto.Amount,
		dto.IsCancellationFee,
		dto.PaymentDate,
		dto.PaymentMethod,
		dto.Status);

	private IActionResult InstallmentError(Error error) => error.Code switch
	{
		"Installment.NotFound"
			=> NotFound(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status404NotFound }),
		"idempotency_conflict" or "payment_conflict"
			=> Conflict(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status409Conflict }),
		_ => BadRequest(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status400BadRequest })
	};
}