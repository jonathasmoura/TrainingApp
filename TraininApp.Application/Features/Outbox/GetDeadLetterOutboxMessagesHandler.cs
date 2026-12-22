using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Outbox
{
	public sealed class GetDeadLetterOutboxMessagesHandler(
		IPaymentOutboxDeadLetterStore deadLetterStore)
		: IQueryHandler<GetDeadLetterOutboxMessagesQuery, PagedResult<PaymentOutboxDeadLetterDto>>
	{
		public Task<PagedResult<PaymentOutboxDeadLetterDto>> Handle(
			GetDeadLetterOutboxMessagesQuery query,
			CancellationToken cancellationToken)
		{
			var normalizedPage = Math.Max(1, query.Page);
			var normalizedPageSize = Math.Clamp(query.PageSize, 1, 100);
			return deadLetterStore.GetDeadLettersAsync(normalizedPage, normalizedPageSize, cancellationToken);
		}
	}
}
