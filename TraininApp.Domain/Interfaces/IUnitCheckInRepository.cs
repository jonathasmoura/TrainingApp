using TraininApp.Domain.Entities;

namespace TraininApp.Domain.Interfaces;

public interface IUnitCheckInRepository
{
	Task<bool> ExistsAsync(Guid unitId, Guid memberId, DateOnly localDate, CancellationToken cancellationToken = default);
	Task<int> CountActiveInWindowAsync(Guid unitId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken = default);
	Task AddAsync(UnitCheckIn checkIn, CancellationToken cancellationToken = default);
}
