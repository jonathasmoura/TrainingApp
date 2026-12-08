using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Installments;
using TraininApp.Domain.Enums;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/installments")]
[ApiExplorerSettings(GroupName = "installments")]
[Authorize(Roles = "Admin,Professional")]
public sealed class InstallmentsController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet("pending")]
	[EndpointSummary("Listar parcelas pendentes")]
	[EndpointDescription("Retorna as parcelas financeiras que ainda aguardam pagamento.")]
	public IActionResult ListPending() => StatusCode(StatusCodes.Status501NotImplemented);

	[HttpPost("{id:guid}/settle-payment")]
	[EndpointSummary("Liquidar parcela")]
	[EndpointDescription("Registra o pagamento de uma parcela usando o método informado.")]
	public async Task<IActionResult> SettlePayment(Guid id, [FromQuery] EPaymentMethod paymentMethod, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
			return Problem(detail: "Idempotency-Key is required and must be at most 128 characters.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid idempotency key.");

		var result = await dispatcher.Send(new SettleInstallmentCommand(id, paymentMethod, idempotencyKey.Trim()), cancellationToken);
		if (result.IsSuccess) return NoContent();
		return result.Error?.Code is "idempotency_conflict" or "payment_conflict"
			? Conflict(result.Error)
			: Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}
}
