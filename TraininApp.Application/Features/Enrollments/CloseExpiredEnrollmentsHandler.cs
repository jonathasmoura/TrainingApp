using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class CloseExpiredEnrollmentsHandler(
	IEnrollmentRepository enrollmentRepository,
	IAcademyUnitRepository academyUnitRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider,
	ILogger<CloseExpiredEnrollmentsHandler> logger)
	: ICommandHandler<CloseExpiredEnrollmentsCommand, int>
{
	private const int BatchSize = 200;

	public async Task<int> Handle(
		CloseExpiredEnrollmentsCommand command,
		CancellationToken cancellationToken)
	{
		var utcNow = timeProvider.GetUtcNow();
		// UTC+14 cobre o fuso horário mais adiantado do planeta; cada matrícula é avaliada contra a data local da sua unidade.
		var maxCandidateLocalDate = DateOnly.FromDateTime(utcNow.AddHours(14).UtcDateTime);

		var candidates = await enrollmentRepository.GetActiveCandidatesForExpirationAsync(
			maxCandidateLocalDate,
			BatchSize,
			cancellationToken);

		if (candidates.Count == 0)
			return 0;

		var unitIds = candidates.Select(c => c.HomeUnitId).Distinct();
		var unitsById = await academyUnitRepository.GetByIdsAsync(unitIds, cancellationToken);

		var closedCount = 0;

		foreach (var enrollment in candidates)
		{
			if (!unitsById.TryGetValue(enrollment.HomeUnitId, out var unit))
				continue;

			var unitLocalDate = unit.GetLocalDate(utcNow);

			// Fechar a matrícula não cancela parcelas abertas (Installments); obrigações financeiras seguem o fluxo normal.
			if (!enrollment.CloseIfExpired(unitLocalDate, utcNow.UtcDateTime))
				continue;

			closedCount++;
			await timelineService.AddEnrollmentClosedAsync(
				enrollment.MemberId,
				enrollment.Id,
				cancellationToken);
		}

		if (closedCount == 0)
			return 0;

		try
		{
			await unitOfWork.SaveChangesAsync(cancellationToken);
			return closedCount;
		}
		catch (DbUpdateConcurrencyException ex)
		{
			// Outra instância da API já processou parte ou todo o lote simultaneamente; o próximo ciclo reavaliará pendentes com idempotência.
			logger.LogWarning(ex, "Concorrência otimista detectada ao encerrar matrículas expiradas; lote será reavaliado no próximo ciclo.");
			return 0;
		}
	}
}