using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Interfaces
{
	public interface IPaymentOutboxDeadLetterStore
	{
		Task<PagedResult<PaymentOutboxDeadLetterDto>> GetDeadLettersAsync(
			int page,
			int pageSize,
			CancellationToken cancellationToken);

		Task<OutboxRequeueOutcome> RequeueAsync(
			Guid outboxMessageId,
			CancellationToken cancellationToken);
	}
}
