using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Interfaces;

public interface IWorkoutPlanRepository : IRepository<WorkoutPlan>
{
	Task<TResult> ExecuteSerializableAsync<TResult>(Func<CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken = default);
	Task<Member?> GetMemberForPrescriptionAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<Professional?> GetProfessionalForPrescriptionAsync(Guid professionalId, CancellationToken cancellationToken = default);
	Task<bool> HasActiveEnrollmentAsync(Guid memberId, DateOnly startDate, CancellationToken cancellationToken = default);
	Task<WorkoutPlan?> GetByIdWithItemsAsync(Guid id, CancellationToken cancellationToken = default);
	Task<WorkoutPlan?> GetActiveByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<int> GetMaxVersionByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<Dictionary<Guid, string>> GetActiveExerciseNamesAsync(IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken = default);
	Task<WorkoutPlanDto?> GetDtoByIdAsync(Guid id, CancellationToken cancellationToken = default);
	Task<WorkoutPlanDto?> GetActiveDtoByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<PagedResult<WorkoutPlanDto>> GetHistoryByMemberIdAsync(Guid memberId, int page, int pageSize, CancellationToken cancellationToken = default);
	void SyncItems(WorkoutPlan plan, IEnumerable<WorkoutItem> previousItems);
}

