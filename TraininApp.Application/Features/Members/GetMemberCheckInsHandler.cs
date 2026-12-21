using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class GetMemberCheckInsHandler(
	IUnitCheckInReadRepository checkInReadRepository)
	: IQueryHandler<GetMemberCheckInsQuery, Result<PagedResult<MemberCheckInDto>>>
{
	public async Task<Result<PagedResult<MemberCheckInDto>>> Handle(
		GetMemberCheckInsQuery query,
		CancellationToken cancellationToken)
	{
		if (query.Page < 1)
			return Result<PagedResult<MemberCheckInDto>>.Failure("InvalidPagination", "O número da página deve ser maior ou igual a 1.");

		if (query.PageSize is < 1 or > 100)
			return Result<PagedResult<MemberCheckInDto>>.Failure("InvalidPagination", "O tamanho da página deve estar entre 1 e 100.");

		if (query.FromUtc.HasValue && query.ToUtc.HasValue && query.FromUtc.Value > query.ToUtc.Value)
			return Result<PagedResult<MemberCheckInDto>>.Failure("InvalidDateRange", "fromUtc não pode ser maior que toUtc.");

		var paged = await checkInReadRepository.GetByMemberAsync(
			query.MemberId,
			query.FromUtc,
			query.ToUtc,
			query.Page,
			query.PageSize,
			cancellationToken);

		return Result<PagedResult<MemberCheckInDto>>.Success(paged);
	}
}

