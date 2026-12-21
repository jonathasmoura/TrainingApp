using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.API.Realtime;

public sealed class PaymentOutboxProcessor(
	IServiceScopeFactory scopeFactory,
	ILogger<PaymentOutboxProcessor> logger) : BackgroundService
{
	private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);
	private const int BatchSize = 20;
	public const int MaxAttempts = 5;

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		while (!stoppingToken.IsCancellationRequested)
		{
			try
			{
				await ProcessBatchAsync(stoppingToken);
				await Task.Delay(PollInterval, stoppingToken);
			}
			catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
			{
				break;
			}
			catch (Exception exception)
			{
				logger.LogError(exception, "Payment outbox processing failed.");
				await Task.Delay(PollInterval, stoppingToken);
			}
		}
	}

	private async Task ProcessBatchAsync(CancellationToken cancellationToken)
	{
		await using var scope = scopeFactory.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var notifier = scope.ServiceProvider.GetRequiredService<IPaymentNotifier>();
		var now = DateTime.UtcNow;
		var messages = await db.PaymentOutboxMessages
			.Where(message => message.ProcessedAtUtc == null
				&& message.DeadLetteredAtUtc == null
				&& (message.NextAttemptAtUtc == null || message.NextAttemptAtUtc <= now)
				&& (message.ClaimedAtUtc == null || message.ClaimedAtUtc <= now - ClaimLease))
			.OrderBy(message => message.CreatedAtUtc)
			.Take(BatchSize)
			.ToListAsync(cancellationToken);

		foreach (var message in messages)
		{
			message.Claim(DateTime.UtcNow);
			try
			{
				await db.SaveChangesAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				db.Entry(message).State = EntityState.Detached;
				continue;
			}

			try
			{
				await notifier.NotifyAsync(message.Id, message.MemberId, message.InstallmentId, cancellationToken);
				message.MarkProcessed(DateTime.UtcNow);

				using var ackCts = IrreversibleOperationPolicy.CreateReconciliationTokenSource();
				await db.SaveChangesAsync(ackCts.Token);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception exception)
			{
				using var stateCts = IrreversibleOperationPolicy.CreateReconciliationTokenSource();

				if (message.Attempts >= MaxAttempts)
				{
					message.MarkDeadLettered(exception.GetType().Name, DateTime.UtcNow);
					await db.SaveChangesAsync(stateCts.Token);
					logger.LogError(
						exception,
						"Payment outbox message {OutboxMessageId} moved to DLQ after {Attempts} attempts.",
						message.Id,
						message.Attempts);
				}
				else
				{
					var retrySeconds = Math.Min(300, Math.Pow(2, Math.Min(message.Attempts, 8)));
					message.MarkFailed(exception.GetType().Name, DateTime.UtcNow.AddSeconds(retrySeconds));
					await db.SaveChangesAsync(stateCts.Token);
					logger.LogWarning(exception, "Payment outbox message {OutboxMessageId} delivery failed.", message.Id);
				}
			}
		}
	}
}
