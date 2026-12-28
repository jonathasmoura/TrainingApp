using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.API.HealthChecks
{
	public sealed class PaymentOutboxHealthCheck(
		AcademyDbContext dbContext,
		TimeProvider timeProvider,
		IOptions<OutboxHealthOptions> options) : IHealthCheck
	{
		public async Task<HealthCheckResult> CheckHealthAsync(
			HealthCheckContext context,
			CancellationToken cancellationToken = default)
		{
			var settings = options.Value;
			var timeout = TimeSpan.FromSeconds(Math.Max(1, settings.ProbeTimeoutSeconds));
			using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeoutCts.CancelAfter(timeout);

			try
			{
				var utcNow = timeProvider.GetUtcNow().UtcDateTime;
				var staleCutoffUtc = utcNow.AddMinutes(-Math.Max(1, settings.MaxPendingAgeMinutes));

				var stalePendingCount = await dbContext.PaymentOutboxMessages
					.AsNoTracking()
					.CountAsync(
						m => m.ProcessedAtUtc == null
							&& m.DeadLetteredAtUtc == null
							&& m.CreatedAtUtc <= staleCutoffUtc,
						timeoutCts.Token);

				var deadLetterCount = await dbContext.PaymentOutboxMessages
					.AsNoTracking()
					.CountAsync(
						m => m.DeadLetteredAtUtc != null,
						timeoutCts.Token);

				var data = new Dictionary<string, object>
				{
					["stalePendingCount"] = stalePendingCount,
					["deadLetterCount"] = deadLetterCount
				};

				if (stalePendingCount > settings.MaxStalePendingCount)
				{
					return HealthCheckResult.Unhealthy(
						"Payment outbox backlog exceeded critical threshold.",
						data: data);
				}

				if (deadLetterCount > settings.MaxDeadLetterWarningCount)
				{
					return HealthCheckResult.Degraded(
						"Payment outbox contains dead-letter messages.",
						data: data);
				}

				return HealthCheckResult.Healthy(
					"Payment outbox operating within thresholds.",
					data: data);
			}
			catch
			{
				return HealthCheckResult.Unhealthy("Payment outbox probe failed.");
			}
		}
	}
}
