using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Outbox
{
	public sealed class RequeueDeadLetterOutboxMessageHandler(
	IPaymentOutboxDeadLetterStore deadLetterStore,
	IOutboxAuditService outboxAuditService,
	IUnitOfWork unitOfWork)
	: ICommandHandler<RequeueDeadLetterOutboxMessageCommand, Result>
	{
		public async Task<Result> Handle(
			RequeueDeadLetterOutboxMessageCommand command,
			CancellationToken cancellationToken)
		{
			var outcome = await deadLetterStore.RequeueAsync(command.OutboxMessageId, cancellationToken);

			if (outcome.Status == EOutboxRequeueStatus.NotFound)
				return Result.Failure("outbox_message_not_found", "A mensagem de outbox informada não foi encontrada.");

			if (outcome.Status == EOutboxRequeueStatus.NotInDeadLetter)
				return Result.Failure("outbox_message_not_in_dlq", "A mensagem informada não está na fila de dead-letter.");

			await outboxAuditService.AddOutboxDeadLetterRequeuedAsync(
				outcome.MemberId!.Value,
				outcome.InstallmentId!.Value,
				command.OutboxMessageId,
				cancellationToken);

			await unitOfWork.SaveChangesAsync(cancellationToken);
			return Result.Success();
		}
	}
}
