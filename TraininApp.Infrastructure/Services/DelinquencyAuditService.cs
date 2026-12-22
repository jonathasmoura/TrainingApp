using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class DelinquencyAuditService(
	AcademyDbContext dbContext,
	TimeProvider timeProvider) : IDelinquencyAuditService
{
	public Task AddInstallmentMarkedOverdueAsync(
		Guid memberId,
		Guid installmentId,
		DateOnly dueDate,
		CancellationToken cancellationToken)
	{
		var occurredAtUtc = timeProvider.GetUtcNow().UtcDateTime;
		var entry = new TimelineEntry(
			memberId,
			null,
			"InstallmentOverdue",
			"Parcela vencida",
			$"A parcela com vencimento em {dueDate:dd/MM/yyyy} foi marcada como inadimplente.",
			occurredAtUtc,
			installmentId,
			"Installment");

		dbContext.TimelineEntries.Add(entry);
		return Task.CompletedTask;
	}
}
