using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class OutboxAuditService(
	AcademyDbContext dbContext,
	TimeProvider timeProvider) : IOutboxAuditService
{
	public async Task AddOutboxDeadLetterRequeuedAsync(
		Guid memberId,
		Guid installmentId,
		Guid outboxMessageId,
		CancellationToken cancellationToken)
	{
		var occurredAtUtc = timeProvider.GetUtcNow().UtcDateTime;
		var entry = new TimelineEntry(
			memberId,
			null,
			"PaymentOutboxRequeued",
			"Notificação de pagamento reenfileirada",
			$"A mensagem de outbox da parcela {installmentId} foi reenfileirada manualmente a partir da DLQ.",
			occurredAtUtc,
			outboxMessageId,
			"PaymentOutboxMessage");

		await dbContext.TimelineEntries.AddAsync(entry, cancellationToken);
	}
}
