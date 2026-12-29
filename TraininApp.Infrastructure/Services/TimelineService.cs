using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class TimelineService(AcademyDbContext dbContext, TimeProvider timeProvider) : ITimelineService
{
	private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

	public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "MemberCreated", "Membro cadastrado", "O membro foi cadastrado com sucesso.", UtcNow, memberId, "Member"), cancellationToken);

	public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(null, professionalId, "ProfessionalCreated", "Profissional cadastrado", "O profissional foi cadastrado com sucesso.", UtcNow, professionalId, "Professional"), cancellationToken);

	public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "EnrollmentCreated", "Matrícula criada", "A matrícula do membro foi criada.", UtcNow, enrollmentId, "Enrollment"), cancellationToken);

	public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "EnrollmentUpdated", "Matrícula atualizada", "Os dados da matrícula foram atualizados.", UtcNow, enrollmentId, "Enrollment"), cancellationToken);

	public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "EnrollmentCancelled", "Matrícula cancelada", "A matrícula do membro foi cancelada.", UtcNow, enrollmentId, "Enrollment"), cancellationToken);

	public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "EnrollmentClosed", "Matrícula encerrada", "A matrícula foi encerrada automaticamente ao atingir o término da vigência.", UtcNow, enrollmentId, "Enrollment"), cancellationToken);

	public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, professionalId, "WorkoutPlanCreated", "Ficha de treino criada", "Uma ficha de treino foi criada para o membro.", UtcNow, workoutPlanId, "WorkoutPlan"), cancellationToken);

	public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, professionalId, "WorkoutPlanUpdated", "Ficha de treino atualizada", "A ficha de treino do membro foi atualizada.", UtcNow, workoutPlanId, "WorkoutPlan"), cancellationToken);

	public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "InstallmentPaid", "Parcela paga", "O pagamento da parcela foi registrado.", UtcNow, installmentId, "Installment"), cancellationToken);

	public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken) =>
		AddAsync(new TimelineEntry(memberId, null, "UnitCheckInRegistered", "Check-in realizado", "O membro realizou check-in na unidade.", UtcNow, checkInId, "UnitCheckIn"), cancellationToken);

	private Task AddAsync(TimelineEntry entry, CancellationToken cancellationToken)
	{
		dbContext.Set<TimelineEntry>().Add(entry);
		return Task.CompletedTask;
	}

	public async Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken)
	{
		var query = Filter(dbContext.Set<TimelineEntry>().AsNoTracking(), fromUtc, toUtc, eventType)
			.Where(item => item.MemberId == memberId);
		return await CreatePageAsync(query, page, pageSize, cancellationToken);
	}

	public async Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken)
	{
		var query = Filter(dbContext.Set<TimelineEntry>().AsNoTracking(), fromUtc, toUtc, eventType)
			.Where(item => item.ProfessionalId == professionalId);
		return await CreatePageAsync(query, page, pageSize, cancellationToken);
	}

	private static async Task<PagedResult<TimelineEntryDto>> CreatePageAsync(
		IQueryable<TimelineEntry> query,
		int page,
		int pageSize,
		CancellationToken cancellationToken)
	{
		if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), "A pagina deve ser maior que 0.");
		if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize), "O tamanho da página deve estar entre 1 e 100.");

		var totalItems = await query.CountAsync(cancellationToken);
		var items = await query
			.OrderByDescending(item => item.OccurredAtUtc)
			.ThenByDescending(item => item.Id)
			.Skip((page - 1) * pageSize)
			.Take(pageSize)
			.Select(item => new TimelineEntryDto(
				item.Id,
				item.MemberId,
				item.ProfessionalId,
				item.EventType,
				item.Title,
				item.Description,
				item.OccurredAtUtc,
				item.RelatedEntityId,
				item.RelatedEntityType))
			.ToListAsync(cancellationToken);

		return new PagedResult<TimelineEntryDto>(items, page, pageSize, totalItems);
	}

	private static IQueryable<TimelineEntry> Filter(IQueryable<TimelineEntry> query, DateTime? fromUtc, DateTime? toUtc, string? eventType)
	{
		if (fromUtc.HasValue) query = query.Where(item => item.OccurredAtUtc >= fromUtc.Value);
		if (toUtc.HasValue) query = query.Where(item => item.OccurredAtUtc <= toUtc.Value);
		if (!string.IsNullOrWhiteSpace(eventType)) query = query.Where(item => item.EventType == eventType);
		return query;
	}

	public Task AddParQRenewedAsync(Guid memberId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId.HasValue
			? $"O questionário PAR-Q do membro foi renovado por '{performedByUserId.Value}'."
			: "O questionário PAR-Q do membro foi renovado.";

		return AddAsync(
			new TimelineEntry(memberId, null, "ParQRenewed", "PAR-Q renovado", description, UtcNow, memberId, "Member"),
			cancellationToken);
	}

	public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId switch
		{
			null => "O questionário PAR-Q do membro foi renovado.",
			var actor when actor == memberUserId => $"O questionário PAR-Q foi renovado pelo próprio membro (UserId: '{actor}').",
			var actor => $"O questionário PAR-Q do membro foi renovado pelo operador/administrador (UserId: '{actor}')."
		};

		return AddAsync(
			new TimelineEntry(memberId, null, "ParQRenewed", "PAR-Q renovado", description, UtcNow, memberId, "Member"),
			cancellationToken);
	}

	public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId.HasValue
			? $"A unidade acadêmica foi cadastrada pelo administrador (UserId: '{performedByUserId.Value}')."
			: "A unidade acadêmica foi cadastrada.";

		return AddAsync(new TimelineEntry(null, null, "AcademyUnitCreated", "Unidade cadastrada", description, UtcNow, unitId, "AcademyUnit"), cancellationToken);
	}

	public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId.HasValue
			? $"Os dados da unidade acadêmica foram atualizados pelo administrador (UserId: '{performedByUserId.Value}')."
			: "Os dados da unidade acadêmica foram atualizados.";

		return AddAsync(new TimelineEntry(null, null, "AcademyUnitUpdated", "Unidade atualizada", description, UtcNow, unitId, "AcademyUnit"), cancellationToken);
	}

	public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId.HasValue
			? $"A unidade acadêmica foi reativada pelo administrador (UserId: '{performedByUserId.Value}')."
			: "A unidade acadêmica foi reativada.";

		return AddAsync(new TimelineEntry(null, null, "AcademyUnitActivated", "Unidade reativada", description, UtcNow, unitId, "AcademyUnit"), cancellationToken);
	}

	public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId.HasValue
			? $"A unidade acadêmica foi desativada pelo administrador (UserId: '{performedByUserId.Value}')."
			: "A unidade acadêmica foi desativada.";

		return AddAsync(new TimelineEntry(null, null, "AcademyUnitDeactivated", "Unidade desativada", description, UtcNow, unitId, "AcademyUnit"), cancellationToken);
	}

	public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken)
	{
		var description = performedByUserId.HasValue
			? $"A unidade de origem do membro foi transferida de '{fromUnitId}' para '{toUnitId}' pelo operador/administrador (UserId: '{performedByUserId.Value}')."
			: $"A unidade de origem do membro foi transferida de '{fromUnitId}' para '{toUnitId}'.";

		return AddAsync(
			new TimelineEntry(memberId, null, "MemberHomeUnitTransferred", "Unidade do membro transferida", description, UtcNow, toUnitId, "AcademyUnit"),
			cancellationToken);
	}
}