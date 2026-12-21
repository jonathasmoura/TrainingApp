using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class UnitCheckInReadRepository(AcademyDbContext dbContext) : IUnitCheckInReadRepository
{
	public async Task<PagedResult<UnitCheckInDto>> GetByUnitAsync(
		Guid unitId,
		Guid? memberId,
		int page,
		int pageSize,
		CancellationToken cancellationToken = default)
	{
		var query = dbContext.UnitCheckIns
			.AsNoTracking()
			.Where(c => c.UnitId == unitId);

		if (memberId.HasValue)
			query = query.Where(c => c.MemberId == memberId.Value);

		var totalItems = await query.CountAsync(cancellationToken);

		var checkIns = await query
			.Skip((page - 1) * pageSize)
			.Take(pageSize)
			.ToListAsync(cancellationToken);

		var memberIds = checkIns.Select(c => c.MemberId).Distinct().ToList();
		var memberNames = await dbContext.Members
			.AsNoTracking()
			.Where(m => memberIds.Contains(m.Id))
			.ToDictionaryAsync(m => m.Id, m => m.Name, cancellationToken);

		var items = checkIns
			.OrderByDescending(c => c.LocalDate)
			.ThenByDescending(c => c.CheckedInAtUtc)
			.ThenByDescending(c => c.Id)
			.Select(c => new UnitCheckInDto(
				c.Id,
				c.UnitId,
				c.MemberId,
				memberNames.GetValueOrDefault(c.MemberId, string.Empty),
				c.EnrollmentId,
				c.LocalDate,
				c.CheckedInAtUtc,
				c.AuthorizedByUserId))
			.ToList();

		return new PagedResult<UnitCheckInDto>(items, page, pageSize, totalItems);
	}

	public async Task<PagedResult<MemberCheckInDto>> GetByMemberAsync(
		Guid memberId,
		DateTimeOffset? fromUtc,
		DateTimeOffset? toUtc,
		int page,
		int pageSize,
		CancellationToken cancellationToken = default)
	{
		var projected = await (
			from checkIn in dbContext.UnitCheckIns.AsNoTracking()
			join unit in dbContext.AcademyUnits.AsNoTracking().IgnoreQueryFilters()
				on checkIn.UnitId equals unit.Id
			where checkIn.MemberId == memberId
			select new MemberCheckInDto(
				checkIn.Id,
				checkIn.MemberId,
				checkIn.UnitId,
				unit.Name,
				checkIn.EnrollmentId,
				checkIn.LocalDate,
				checkIn.CheckedInAtUtc,
				checkIn.AuthorizedByUserId))
			.ToListAsync(cancellationToken);

		IEnumerable<MemberCheckInDto> filtered = projected;

		if (fromUtc.HasValue)
			filtered = filtered.Where(c => c.CheckedInAtUtc >= fromUtc.Value);

		if (toUtc.HasValue)
			filtered = filtered.Where(c => c.CheckedInAtUtc <= toUtc.Value);

		var ordered = filtered
			.OrderByDescending(c => c.CheckedInAtUtc)
			.ThenByDescending(c => c.Id)
			.ToList();

		var totalItems = ordered.Count;
		var items = ordered
			.Skip((page - 1) * pageSize)
			.Take(pageSize)
			.ToList();

		return new PagedResult<MemberCheckInDto>(items, page, pageSize, totalItems);
	}
}
