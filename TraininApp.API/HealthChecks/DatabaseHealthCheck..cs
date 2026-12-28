using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.API.HealthChecks
{
	public sealed class DatabaseHealthCheck(
		AcademyDbContext dbContext,
		IOptions<OutboxHealthOptions> options) : IHealthCheck
	{
		public async Task<HealthCheckResult> CheckHealthAsync(
			HealthCheckContext context,
			CancellationToken cancellationToken = default)
		{
			var timeout = TimeSpan.FromSeconds(Math.Max(1, options.Value.ProbeTimeoutSeconds));
			using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeoutCts.CancelAfter(timeout);

			try
			{
				var canConnect = await dbContext.Database.CanConnectAsync(timeoutCts.Token);
				return canConnect
					? HealthCheckResult.Healthy("Database connection succeeded.")
					: HealthCheckResult.Unhealthy("Database unavailable.");
			}
			catch
			{
				return HealthCheckResult.Unhealthy("Database unavailable.");
			}
		}
	}
}
