using Microsoft.EntityFrameworkCore;
using System.Data;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class WorkoutPlanRepository(AcademyDbContext db, TimeProvider timeProvider) : Repository<WorkoutPlan>(db), IWorkoutPlanRepository
{
	public async Task<TResult> ExecuteSerializableAsync<TResult>(
			Func<CancellationToken, Task<TResult>> operation,
			CancellationToken cancellationToken = default)
	{
		if (!db.Database.IsRelational())
			return await operation(cancellationToken);

		await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
		try
		{
			var result = await operation(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return result;
		}
		catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 1205)
		{
			await transaction.RollbackAsync(cancellationToken);
			throw new TraininApp.Application.Exceptions.ConcurrencyConflictException(
				"Conflito de concorrência (deadlock) ao prescrever ficha de treino. Tente novamente.",
				ex);
		}
		catch
		{
			await transaction.RollbackAsync(cancellationToken);
			throw;
		}
	}

	public Task<Member?> GetMemberForPrescriptionAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> db.Members
			.AsNoTracking()
			.SingleOrDefaultAsync(m => m.Id == memberId && m.Active, cancellationToken);

	public Task<Professional?> GetProfessionalForPrescriptionAsync(Guid professionalId, CancellationToken cancellationToken = default)
		=> db.Professionals
			.AsNoTracking()
			.SingleOrDefaultAsync(p => p.Id == professionalId && p.Active, cancellationToken);

	public Task<bool> HasActiveEnrollmentAsync(Guid memberId, DateOnly startDate, CancellationToken cancellationToken = default)
		=> db.Enrollments
			.AsNoTracking()
			.AnyAsync(e =>
				e.MemberId == memberId &&
				e.Active &&
				e.Status == EEnrollmentStatus.Active &&
				e.StartDate <= startDate &&
				e.EndDate >= startDate,
				cancellationToken);

	public Task<WorkoutPlan?> GetByIdWithItemsAsync(Guid id, CancellationToken cancellationToken = default)
		=> db.WorkoutPlans
			.Include(wp => wp.Items)
			.SingleOrDefaultAsync(wp => wp.Id == id, cancellationToken);

	public Task<WorkoutPlan?> GetActiveByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> db.WorkoutPlans
			.Include(wp => wp.Items)
			.SingleOrDefaultAsync(wp => wp.MemberId == memberId && wp.Status == EWorkoutPlanStatus.Active, cancellationToken);

	public async Task<int> GetMaxVersionByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> await db.WorkoutPlans
			.AsNoTracking()
			.Where(wp => wp.MemberId == memberId)
			.Select(wp => (int?)wp.Version)
			.MaxAsync(cancellationToken) ?? 0;

	public Task<Dictionary<Guid, string>> GetActiveExerciseNamesAsync(IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken = default)
	{
		if (exerciseIds.Count == 0)
			return Task.FromResult(new Dictionary<Guid, string>());

		return db.Exercises
			.AsNoTracking()
			.Where(e => exerciseIds.Contains(e.Id) && e.Active)
			.ToDictionaryAsync(e => e.Id, e => e.Name, cancellationToken);
	}

	public Task<WorkoutPlanDto?> GetDtoByIdAsync(Guid id, CancellationToken cancellationToken = default)
		=> ProjectToDto(db.WorkoutPlans.AsNoTracking().IgnoreQueryFilters().Where(wp => wp.Id == id && wp.Active))
			.SingleOrDefaultAsync(cancellationToken);

	public Task<WorkoutPlanDto?> GetActiveDtoByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> ProjectToDto(db.WorkoutPlans.AsNoTracking().IgnoreQueryFilters().Where(wp => wp.MemberId == memberId && wp.Status == EWorkoutPlanStatus.Active && wp.Active))
			.SingleOrDefaultAsync(cancellationToken);

	public async Task<PagedResult<WorkoutPlanDto>> GetHistoryByMemberIdAsync(Guid memberId, int page, int pageSize, CancellationToken cancellationToken = default)
	{
		var normalizedPage = Math.Max(1, page);
		var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
		var skip = (int)Math.Min(((long)normalizedPage - 1) * normalizedPageSize, int.MaxValue);

		var baseQuery = db.WorkoutPlans
			.AsNoTracking()
			.IgnoreQueryFilters()
			.Where(wp => wp.MemberId == memberId && wp.Active);

		var totalCount = await baseQuery.CountAsync(cancellationToken);

		var items = await ProjectToDto(
				baseQuery
					.OrderByDescending(wp => wp.Version)
					.ThenByDescending(wp => wp.CreatedAt)
					.ThenByDescending(wp => wp.Id)
					.Skip(skip)
					.Take(normalizedPageSize))
			.ToListAsync(cancellationToken);

		return new PagedResult<WorkoutPlanDto>(items, totalCount, normalizedPage, normalizedPageSize);
	}

	public new void Add(WorkoutPlan entity)
	{
		if (entity.Items.Count == 0)
			throw new DomainException("A ficha de treino deve conter ao menos um exercício.");

		base.Add(entity);
	}

	private IQueryable<WorkoutPlanDto> ProjectToDto(IQueryable<WorkoutPlan> query)
	{
		var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

		return query.Select(wp => new WorkoutPlanDto(
			wp.Id,
			wp.MemberId,
			wp.ProfessionalId,
			wp.Goal,
			wp.Notes,
			wp.Version,
			wp.Status,
			wp.ExpirationDate < today,
			wp.StartDate,
			wp.ExpirationDate,
			wp.CreatedAt,
			wp.UpdatedAt,
			wp.ClosedAt,
			wp.Items
				.Where(i => i.Active)
				.OrderBy(i => i.Split)
				.ThenBy(i => i.Order)
				.Select(i => new WorkoutItemDto(
					i.Id,
					i.ExerciseId,
					i.Exercise != null ? i.Exercise.Name : string.Empty,
					i.Split,
					i.Order,
					i.Sets,
					i.Repetitions,
					i.Weight,
					i.RestSeconds,
					i.Notes))
				.ToList()));
	}

	public void SyncItems(WorkoutPlan plan, IEnumerable<WorkoutItem> previousItems)
	{
		var currentIds = plan.Items.Select(i => i.Id).ToHashSet();

		foreach (var oldItem in previousItems.Where(old => !currentIds.Contains(old.Id)))
		{
			db.WorkoutItems.Remove(oldItem);
		}

		foreach (var newItem in plan.Items)
		{
			var entry = db.Entry(newItem);
			if (entry.State is EntityState.Detached or EntityState.Modified)
			{
				entry.State = EntityState.Added;
			}
		}
	}

}