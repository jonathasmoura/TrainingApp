using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Interfaces;

public interface IUnitCheckInRepository
{
	Task<bool> ExistsAsync(Guid unitId, Guid memberId, DateOnly localDate, CancellationToken cancellationToken = default);
	Task AddAsync(UnitCheckIn checkIn, CancellationToken cancellationToken = default);
}
