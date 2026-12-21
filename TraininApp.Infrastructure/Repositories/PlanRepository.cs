using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Application.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class PlanRepository(AcademyDbContext db) : Repository<Plan>(db), IPlanRepository
{
	public async Task<IReadOnlyList<Plan>> ListAsync(CancellationToken cancellationToken = default) =>
		await Db.Plans.AsNoTracking().ToListAsync(cancellationToken);

	public Task<Plan?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) =>
		Db.Plans.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

	public async Task<PagedResult<Plan>> ListPagedAsync(int page, int pageSize, bool? active = null, string? search = null, CancellationToken cancellationToken = default)
	{
		var query = Db.Plans.IgnoreQueryFilters().AsNoTracking();
		if (active.HasValue) query = query.Where(x => x.Active == active.Value);
		if (!string.IsNullOrWhiteSpace(search))
		{
			var normalizedSearch = search.Trim().ToLower();
			query = query.Where(x => x.Name.ToLower().Contains(normalizedSearch));
		}
		var totalItems = await query.CountAsync(cancellationToken);
		var items = await query.OrderBy(x => x.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
		return new PagedResult<Plan>(items, page, pageSize, totalItems);
	}

	public Task<bool> ExistsByNameAsync(string name, Guid? excludePlanId = null, CancellationToken cancellationToken = default)
	{
		var normalizedName = name.Trim().ToLower();
		var query = Db.Plans.IgnoreQueryFilters().Where(x => x.Name.ToLower() == normalizedName);
		if (excludePlanId.HasValue) query = query.Where(x => x.Id != excludePlanId.Value);
		return query.AnyAsync(cancellationToken);
	}

	public Task<bool> HasActiveEnrollmentsAsync(Guid planId, CancellationToken cancellationToken = default) =>
		Db.Enrollments.AnyAsync(x => x.PlanId == planId && x.Status == EEnrollmentStatus.Active, cancellationToken);

	public void Remove(Plan plan) => Db.Plans.Remove(plan);
}