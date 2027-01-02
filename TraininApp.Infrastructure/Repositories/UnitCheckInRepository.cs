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

	public async Task<int> CountActiveInWindowAsync(Guid unitId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken = default)
	{
		var minLocalDate = DateOnly.FromDateTime(windowStartUtc.UtcDateTime).AddDays(-1);
		var maxLocalDate = DateOnly.FromDateTime(windowEndUtc.UtcDateTime).AddDays(1);

		var candidates = await dbContext.UnitCheckIns
			.AsNoTracking()
			.Where(c => c.UnitId == unitId
				&& c.LocalDate >= minLocalDate
				&& c.LocalDate <= maxLocalDate)
			.Select(c => c.CheckedInAtUtc)
			.ToListAsync(cancellationToken);

		return candidates.Count(checkedInAtUtc =>
			checkedInAtUtc >= windowStartUtc &&
			checkedInAtUtc <= windowEndUtc);
	}

	public async Task AddAsync(UnitCheckIn checkIn, CancellationToken cancellationToken = default)
		=> await dbContext.UnitCheckIns.AddAsync(checkIn, cancellationToken);
}

