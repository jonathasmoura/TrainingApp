using TraininApp.Domain.Entities;
using TraininApp.Application.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Interfaces;

public interface IExerciseRepository : IRepository<Exercise>
{
	Task<IReadOnlyList<Exercise>> ListAsync(CancellationToken cancellationToken = default);
	Task<PagedResult<Exercise>> ListPagedAsync(int page, int pageSize, bool? active = null, EMuscleGroup? muscleGroup = null, EDifficultyLevel? difficulty = null, string? search = null, CancellationToken cancellationToken = default);
	Task<bool> ExistsByNameAsync(string name, Guid? excludeExerciseId = null, CancellationToken cancellationToken = default);
	Task<bool> HasWorkoutItemsAsync(Guid exerciseId, CancellationToken cancellationToken = default);
	Task<Exercise?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default);
	void Remove(Exercise exercise);
}

