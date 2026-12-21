using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Interfaces;

public interface IUnitCheckInReadRepository
{
	Task<PagedResult<UnitCheckInDto>> GetByUnitAsync(
		Guid unitId,
		Guid? memberId,
		int page,
		int pageSize,
		CancellationToken cancellationToken = default);

	Task<PagedResult<MemberCheckInDto>> GetByMemberAsync(
		Guid memberId,
		DateTimeOffset? fromUtc,
		DateTimeOffset? toUtc,
		int page,
		int pageSize,
		CancellationToken cancellationToken = default);
}

