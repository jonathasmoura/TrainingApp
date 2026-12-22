using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Outbox
{
	public sealed record GetDeadLetterOutboxMessagesQuery(
		int Page = 1,
		int PageSize = 20) : IQuery<PagedResult<PaymentOutboxDeadLetterDto>>;
}
