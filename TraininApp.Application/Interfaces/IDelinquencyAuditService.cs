using TraininApp.Domain.Entities;
using TraininApp.Application.Common;

namespace TraininApp.Application.Interfaces;

public interface IDelinquencyAuditService
{
	Task AddInstallmentMarkedOverdueAsync(
		Guid memberId,
		Guid installmentId,
		DateOnly dueDate,
		CancellationToken cancellationToken);
}

