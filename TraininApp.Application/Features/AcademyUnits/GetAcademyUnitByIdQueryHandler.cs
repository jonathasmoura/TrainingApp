using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class GetAcademyUnitByIdQueryHandler(IAcademyUnitRepository repository)
		: IQueryHandler<GetAcademyUnitByIdQuery, Result<AcademyUnitDto>>
	{
		public async Task<Result<AcademyUnitDto>> Handle(GetAcademyUnitByIdQuery query, CancellationToken cancellationToken)
		{
			var unit = query.IncludeInactive
				? await repository.GetByIdIncludingInactiveAsync(query.Id, cancellationToken)
				: await repository.GetByIdAsync(query.Id, cancellationToken);

			if (unit is null)
				return Result<AcademyUnitDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

			return Result<AcademyUnitDto>.Success(new AcademyUnitDto(
				unit.Id,
				unit.Code,
				unit.Name,
				unit.TaxId,
				unit.TimeZoneId,
				unit.Active,
				unit.CreatedAt,
				unit.UpdatedAt));
		}
	}
}
