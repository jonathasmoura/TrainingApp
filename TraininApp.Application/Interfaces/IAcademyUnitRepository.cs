using TraininApp.Domain.Entities;
using TraininApp.Application.Common;

namespace TraininApp.Application.Interfaces;

public interface IAcademyUnitRepository : IRepository<AcademyUnit>
{
	Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default);
	Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default);
	Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
	Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default);
}

