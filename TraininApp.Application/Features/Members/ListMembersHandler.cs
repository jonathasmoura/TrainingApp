using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class ListMembersHandler(IMemberRepository repository) : IQueryHandler<ListMembersQuery, PagedResult<MemberDto>>
{
	public async Task<PagedResult<MemberDto>> Handle(ListMembersQuery query, CancellationToken cancellationToken)
	{
		var result = await repository.ListPagedAsync(
			query.Page,
			query.PageSize,
			query.Active,
			query.ParQSigned,
			query.Search,
			query.HomeUnitId,
			cancellationToken);

		return new PagedResult<MemberDto>(result.Items.Select(CreateMemberHandler.ToDto).ToList(), result.Page, result.PageSize, result.TotalItems);
	}
}
