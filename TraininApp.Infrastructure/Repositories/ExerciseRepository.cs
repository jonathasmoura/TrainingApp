using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Application.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class ExerciseRepository(AcademyDbContext db) : Repository<Exercise>(db), IExerciseRepository
{
	public async Task<IReadOnlyList<Exercise>> ListAsync(CancellationToken cancellationToken = default) => await db.Exercises.Where(x => x.Active).AsNoTracking().ToListAsync(cancellationToken);

	public async Task<PagedResult<Exercise>> ListPagedAsync(int page, int pageSize, bool? active = null, EMuscleGroup? muscleGroup = null, EDifficultyLevel? difficulty = null, string? search = null, CancellationToken cancellationToken = default)
	{
		var query = db.Exercises.AsNoTracking();
		if (active.HasValue) query = query.Where(x => x.Active == active.Value);
		if (muscleGroup.HasValue) query = query.Where(x => x.PrimaryMuscleGroup == muscleGroup.Value);
		if (difficulty.HasValue) query = query.Where(x => x.Difficulty == difficulty.Value);
		if (!string.IsNullOrWhiteSpace(search))
		{
			var normalizedSearch = search.Trim().ToLower();
			query = query.Where(x => x.Name.ToLower().Contains(normalizedSearch));
		}
		var totalItems = await query.CountAsync(cancellationToken);
		var items = await query.OrderBy(x => x.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
		return new PagedResult<Exercise>(items, page, pageSize, totalItems);
	}

	public Task<bool> ExistsByNameAsync(string name, Guid? excludeExerciseId = null, CancellationToken cancellationToken = default)
	{
		var normalizedName = name.Trim().ToLower();
		var query = db.Exercises.Where(x => x.Name.ToLower() == normalizedName);
		if (excludeExerciseId.HasValue) query = query.Where(x => x.Id != excludeExerciseId.Value);
		return query.AnyAsync(cancellationToken);
	}

	public Task<bool> HasWorkoutItemsAsync(Guid exerciseId, CancellationToken cancellationToken = default) => db.WorkoutItems.AnyAsync(x => x.ExerciseId == exerciseId, cancellationToken);

	public void Remove(Exercise exercise) => db.Exercises.Remove(exercise);

	public Task<Exercise?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) =>
		db.Exercises.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
}
