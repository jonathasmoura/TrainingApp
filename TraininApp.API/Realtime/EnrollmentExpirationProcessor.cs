using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.API.Realtime;

public sealed class EnrollmentExpirationProcessor(
	IServiceScopeFactory scopeFactory,
	ILogger<EnrollmentExpirationProcessor> logger) : BackgroundService
{
	private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(15);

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
				logger.LogError(exception, "Enrollment expiration processing failed.");
				await Task.Delay(PollInterval, stoppingToken);
			}
		}
	}

	private async Task ProcessBatchAsync(CancellationToken cancellationToken)
	{
		await using var scope = scopeFactory.CreateAsyncScope();
		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
		var closedCount = await dispatcher.Send(new CloseExpiredEnrollmentsCommand(), cancellationToken);

		if (closedCount > 0)
		{
			logger.LogInformation("Closed {Count} expired enrollment(s).", closedCount);
		}
	}
}
