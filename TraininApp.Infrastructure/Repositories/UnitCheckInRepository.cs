using Microsoft.EntityFrameworkCore;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class UnitCheckInRepository(AcademyDbContext dbContext) : IUnitCheckInRepository
{
	public Task<bool> ExistsAsync(Guid unitId, Guid memberId, DateOnly localDate, CancellationToken cancellationToken = default)
		=> dbContext.UnitCheckIns
			.AsNoTracking()
			.AnyAsync(c => c.UnitId == unitId && c.MemberId == memberId && c.LocalDate == localDate, cancellationToken);

	public async Task AddAsync(UnitCheckIn checkIn, CancellationToken cancellationToken = default)
		=> await dbContext.UnitCheckIns.AddAsync(checkIn, cancellationToken);
}
