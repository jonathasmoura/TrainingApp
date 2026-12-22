using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.API.Realtime;

public sealed class InstallmentDelinquencyProcessor(
	IServiceScopeFactory scopeFactory,
	ILogger<InstallmentDelinquencyProcessor> logger) : BackgroundService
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
				logger.LogError(exception, "Installment delinquency processing failed.");
				await Task.Delay(PollInterval, stoppingToken);
			}
		}
	}

	private async Task ProcessBatchAsync(CancellationToken cancellationToken)
	{
		await using var scope = scopeFactory.CreateAsyncScope();
		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
		var markedCount = await dispatcher.Send(new MarkOverdueInstallmentsCommand(), cancellationToken);

		if (markedCount > 0)
		{
			logger.LogInformation("Marked {Count} installment(s) as overdue.", markedCount);
		}
	}
}
