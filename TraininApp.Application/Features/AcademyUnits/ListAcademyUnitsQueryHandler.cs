using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class ListAcademyUnitsQueryHandler(IReadOnlyAcademyContext context)
		: IQueryHandler<ListAcademyUnitsQuery, PagedResult<AcademyUnitDto>>
	{
		public async Task<PagedResult<AcademyUnitDto>> Handle(ListAcademyUnitsQuery query, CancellationToken cancellationToken)
		{
			var page = Math.Max(1, query.Page);
			var pageSize = Math.Clamp(query.PageSize, 1, 100);

			var baseQuery = query.IncludeInactive
				? context.AcademyUnits.IgnoreQueryFilters().AsNoTracking()
				: context.AcademyUnits.AsNoTracking();

			if (!query.IncludeInactive)
			{
				baseQuery = baseQuery.Where(u => u.Active);
			}
			else if (query.Active.HasValue)
			{
				baseQuery = baseQuery.Where(u => u.Active == query.Active.Value);
			}

			if (!string.IsNullOrWhiteSpace(query.Search))
			{
				var term = query.Search.Trim().ToLowerInvariant();
				var digitsTerm = new string(term.Where(char.IsDigit).ToArray());

				baseQuery = digitsTerm.Length > 0
					? baseQuery.Where(u =>
						u.Code.ToLower().Contains(term) ||
						u.Name.ToLower().Contains(term) ||
						u.TaxId.Contains(digitsTerm))
					: baseQuery.Where(u =>
						u.Code.ToLower().Contains(term) ||
						u.Name.ToLower().Contains(term));
			}

			var totalItems = await baseQuery.CountAsync(cancellationToken);

			var items = await baseQuery
				.OrderBy(u => u.Name)
				.ThenBy(u => u.Code)
				.ThenBy(u => u.Id)
				.Skip((page - 1) * pageSize)
				.Take(pageSize)
				.Select(u => new AcademyUnitDto(
					u.Id,
					u.Code,
					u.Name,
					u.TaxId,
					u.TimeZoneId,
					u.Active,
					u.CreatedAt,
					u.UpdatedAt))
				.ToListAsync(cancellationToken);

			return new PagedResult<AcademyUnitDto>(items, page, pageSize, totalItems);
		}
	}
}
