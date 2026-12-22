using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class AcademyUnitRepository(AcademyDbContext db) : IAcademyUnitRepository
{
	public Task<AcademyUnit?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
		=> db.AcademyUnits.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

	public Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default)
		=> db.AcademyUnits.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

	public async Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default)
		=> await db.AcademyUnits.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);

	public Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default)
		=> db.AcademyUnits.AnyAsync(x => x.Id == id, cancellationToken);

	public void Add(AcademyUnit entity) => db.AcademyUnits.Add(entity);

	public void Update(AcademyUnit entity) => db.AcademyUnits.Update(entity);

	public async Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
	{
		var distinctIds = ids.Distinct().ToArray();
		if (distinctIds.Length == 0)
			return new Dictionary<Guid, AcademyUnit>();

		return await db.AcademyUnits
			.IgnoreQueryFilters()
			.AsNoTracking()
			.Where(x => distinctIds.Contains(x.Id))
			.ToDictionaryAsync(x => x.Id, cancellationToken);
	}
}
