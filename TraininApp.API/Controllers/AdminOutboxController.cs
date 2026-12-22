using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Features.Outbox;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/admin/outbox")]
[ApiExplorerSettings(GroupName = "admin")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AdminOutboxController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet("dead-letters")]
	[EndpointSummary("Listar mensagens da Dead-Letter Queue da Outbox")]
	[EndpointDescription("Retorna de forma paginada as mensagens de notificação de pagamento que esgotaram as tentativas de entrega.")]
	public async Task<IActionResult> ListDeadLetters(
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(
			new GetDeadLetterOutboxMessagesQuery(page, pageSize),
			cancellationToken);
		return Ok(result);
	}

	[HttpPost("dead-letters/{id:guid}/requeue")]
	[EndpointSummary("Reenfileirar mensagem da Dead-Letter Queue")]
	[EndpointDescription("Reseta os contadores de falha de uma mensagem em dead-letter para novo processamento pelo worker da Outbox.")]
	public async Task<IActionResult> RequeueDeadLetter(
		Guid id,
		CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(
			new RequeueDeadLetterOutboxMessageCommand(id),
			cancellationToken);

		if (!result.IsSuccess)
			return MapError(result.Error!);

		return NoContent();
	}

	private IActionResult MapError(Error error)
	{
		var statusCode = error.Code switch
		{
			"outbox_message_not_found" => StatusCodes.Status404NotFound,
			"outbox_message_not_in_dlq" => StatusCodes.Status409Conflict,
			_ => StatusCodes.Status400BadRequest
		};

		return Problem(
			statusCode: statusCode,
			title: error.Code,
			detail: error.Message);
	}
}
