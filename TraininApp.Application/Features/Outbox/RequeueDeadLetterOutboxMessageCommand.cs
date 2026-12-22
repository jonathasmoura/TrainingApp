using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Outbox
{
	public sealed record RequeueDeadLetterOutboxMessageCommand(Guid OutboxMessageId) : ICommand<Result>;
}
