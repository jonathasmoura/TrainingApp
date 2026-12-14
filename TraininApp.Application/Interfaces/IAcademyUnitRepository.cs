using TraininApp.Domain.Entities;
using TraininApp.Application.Common;

namespace TraininApp.Application.Interfaces;

public interface IPlanRepository : IRepository<Plan>
{
	Task<IReadOnlyList<Plan>> ListAsync(CancellationToken cancellationToken = default);
	Task<PagedResult<Plan>> ListPagedAsync(int page, int pageSize, bool? active = null, string? search = null, CancellationToken cancellationToken = default);
	Task<bool> ExistsByNameAsync(string name, Guid? excludePlanId = null, CancellationToken cancellationToken = default);
	Task<bool> HasActiveEnrollmentsAsync(Guid planId, CancellationToken cancellationToken = default);
	Task<Plan?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default);
	void Remove(Plan plan);
}

