using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;


public sealed class PaymentOutboxDeadLetterStore(AcademyDbContext dbContext) : IPaymentOutboxDeadLetterStore
{
	public async Task<PagedResult<PaymentOutboxDeadLetterDto>> GetDeadLettersAsync(
		int page,
		int pageSize,
		CancellationToken cancellationToken)
	{
		var baseQuery = dbContext.PaymentOutboxMessages
			.AsNoTracking()
			.Where(m => m.DeadLetteredAtUtc != null);

		var totalItems = await baseQuery.CountAsync(cancellationToken);

		var items = await baseQuery
			.OrderByDescending(m => m.DeadLetteredAtUtc)
			.ThenBy(m => m.Id)
			.Skip((page - 1) * pageSize)
			.Take(pageSize)
			.Select(m => new PaymentOutboxDeadLetterDto(
				m.Id,
				m.MemberId,
				m.InstallmentId,
				m.CreatedAtUtc,
				m.DeadLetteredAtUtc!.Value,
				m.Attempts,
				m.LastError))
			.ToListAsync(cancellationToken);

		return new PagedResult<PaymentOutboxDeadLetterDto>(items, page, pageSize, totalItems);
	}

	public async Task<OutboxRequeueOutcome> RequeueAsync(
		Guid outboxMessageId,
		CancellationToken cancellationToken)
	{
		var message = await dbContext.PaymentOutboxMessages
			.SingleOrDefaultAsync(m => m.Id == outboxMessageId, cancellationToken);

		if (message is null)
			return new OutboxRequeueOutcome(EOutboxRequeueStatus.NotFound);

		if (message.DeadLetteredAtUtc is null)
			return new OutboxRequeueOutcome(EOutboxRequeueStatus.NotInDeadLetter);

		message.RequeueFromDeadLetter();
		return new OutboxRequeueOutcome(EOutboxRequeueStatus.Requeued, message.MemberId, message.InstallmentId);
	}
}

