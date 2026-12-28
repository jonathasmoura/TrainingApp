using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using System.Data;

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

	public Task<bool> ExistsCodeAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default)
	{
		var query = db.AcademyUnits.Where(x => x.Code == normalizedCode);
		if (excludeId.HasValue)
			query = query.Where(x => x.Id != excludeId.Value);

		return query.AnyAsync(cancellationToken);
	}

	public Task<bool> ExistsTaxIdAsync(string normalizedTaxId, Guid? excludeId = null, CancellationToken cancellationToken = default)
	{
		var query = db.AcademyUnits.Where(x => x.TaxId == normalizedTaxId);
		if (excludeId.HasValue)
			query = query.Where(x => x.Id != excludeId.Value);

		return query.AnyAsync(cancellationToken);
	}

	public async Task<bool> HasActiveDependenciesAsync(Guid unitId, CancellationToken cancellationToken = default)
	{
		var hasActiveMembers = await db.Members
			.AnyAsync(m => m.HomeUnitId == unitId, cancellationToken);

		if (hasActiveMembers)
			return true;

		return await db.Enrollments
			.AnyAsync(e => e.HomeUnitId == unitId
				&& (e.Status == EEnrollmentStatus.Active
					|| e.Status == EEnrollmentStatus.Pending
					|| e.Status == EEnrollmentStatus.Frozen),
				cancellationToken);
	}

	public async Task<bool> TryDeactivateIfNoActiveDependenciesAsync(AcademyUnit unit, DateTime utcNow, CancellationToken cancellationToken = default)
	{
		if (db.Database.IsSqlServer())
		{
			await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
			await db.Database.ExecuteSqlInterpolatedAsync(
				$"SELECT 1 FROM [AcademyUnits] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {unit.Id}",
				cancellationToken);

			if (await HasActiveDependenciesAsync(unit.Id, cancellationToken))
			{
				await transaction.RollbackAsync(cancellationToken);
				return false;
			}

			unit.Deactivate(utcNow);
			db.AcademyUnits.Update(unit);
			await db.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return true;
		}

		if (await HasActiveDependenciesAsync(unit.Id, cancellationToken))
			return false;

		unit.Deactivate(utcNow);
		db.AcademyUnits.Update(unit);
		return true;
	}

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
