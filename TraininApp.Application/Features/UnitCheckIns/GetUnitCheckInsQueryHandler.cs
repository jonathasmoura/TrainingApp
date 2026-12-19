using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.UnitCheckIns
{
	public sealed class GetUnitCheckInsQueryHandler(
		IUnitCheckInReadRepository readRepository) : IQueryHandler<GetUnitCheckInsQuery, PagedResult<UnitCheckInDto>>
	{
		public Task<PagedResult<UnitCheckInDto>> Handle(GetUnitCheckInsQuery query, CancellationToken cancellationToken)
		{
			if (query.UnitId == Guid.Empty)
				throw new ArgumentException("O identificador da unidade é obrigatório.", nameof(query));

			var safePage = Math.Max(1, query.Page);
			var safePageSize = Math.Clamp(query.PageSize, 1, 100);

			return readRepository.GetByUnitAsync(
				query.UnitId,
				query.MemberId,
				safePage,
				safePageSize,
				cancellationToken);

		}
	}

}
