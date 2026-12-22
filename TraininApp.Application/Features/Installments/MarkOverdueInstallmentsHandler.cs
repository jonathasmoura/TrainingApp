using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Installments;

public sealed class MarkOverdueInstallmentsHandler(
	IInstallmentRepository installmentRepository,
	IAcademyUnitRepository academyUnitRepository,
	IDelinquencyAuditService delinquencyAuditService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider)
	: ICommandHandler<MarkOverdueInstallmentsCommand, int>
{
	public async Task<int> Handle(
		MarkOverdueInstallmentsCommand command,
		CancellationToken cancellationToken)
	{
		var utcNow = timeProvider.GetUtcNow();
		var maxCandidateLocalDate = DateOnly.FromDateTime(utcNow.AddHours(14).UtcDateTime);

		var candidates = await installmentRepository.GetPendingCandidatesForOverdueAsync(
			maxCandidateLocalDate,
			cancellationToken);

		if (candidates.Count == 0)
			return 0;

		var unitIds = candidates.Select(c => c.UnitId).Distinct();
		var unitsById = await academyUnitRepository.GetByIdsAsync(unitIds, cancellationToken);

		var transitionedCount = 0;

		foreach (var installment in candidates)
		{
			if (!unitsById.TryGetValue(installment.UnitId, out var unit))
				continue;

			var unitLocalDate = unit.GetLocalDate(utcNow);
			if (!installment.MarkAsOverdue(unitLocalDate, utcNow.UtcDateTime))
				continue;

			transitionedCount++;
			await delinquencyAuditService.AddInstallmentMarkedOverdueAsync(
				installment.Enrollment.MemberId,
				installment.Id,
				installment.DueDate,
				cancellationToken);
		}

		if (transitionedCount > 0)
			await unitOfWork.SaveChangesAsync(cancellationToken);

		return transitionedCount;
	}
}

