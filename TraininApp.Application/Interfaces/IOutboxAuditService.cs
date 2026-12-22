using TraininApp.Application.Common;
using TraininApp.Application.DTOs;

namespace TraininApp.Application.Interfaces;

public interface IOutboxAuditService
{
	Task AddOutboxDeadLetterRequeuedAsync(
		Guid memberId,
		Guid installmentId,
		Guid outboxMessageId,
		CancellationToken cancellationToken);
}
