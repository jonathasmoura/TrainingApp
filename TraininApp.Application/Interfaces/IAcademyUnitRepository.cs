using TraininApp.Domain.Entities;
using TraininApp.Application.Common;

namespace TraininApp.Application.Interfaces;

public interface IAcademyUnitRepository : IRepository<AcademyUnit>
{
	Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default);
	Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default);
	Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
	Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default);
	Task<bool> ExistsCodeAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default);
	Task<bool> ExistsTaxIdAsync(string normalizedTaxId, Guid? excludeId = null, CancellationToken cancellationToken = default);
	Task<bool> HasActiveDependenciesAsync(Guid unitId, CancellationToken cancellationToken = default);
	Task<bool> TryDeactivateIfNoActiveDependenciesAsync(AcademyUnit unit, DateTime utcNow, CancellationToken cancellationToken = default);
}

