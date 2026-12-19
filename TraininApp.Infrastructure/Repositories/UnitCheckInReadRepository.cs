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
			.Where(x => x.UnitId == unitId);

		if (memberId.HasValue)
			query = query.Where(x => x.MemberId == memberId.Value);

		var totalItems = await query.CountAsync(cancellationToken);

		var items = await query
			.OrderByDescending(x => x.LocalDate)
			.ThenByDescending(x => x.Id)
			.Skip((page - 1) * pageSize)
			.Take(pageSize)
			.Select(x => new UnitCheckInDto(
				x.Id,
				x.UnitId,
				x.MemberId,
				x.EnrollmentId,
				x.CheckedInAtUtc,
				x.LocalDate,
				x.AuthorizedByUserId))
			.ToListAsync(cancellationToken);

		return new PagedResult<UnitCheckInDto>(items, page, pageSize, totalItems);
	}
}
