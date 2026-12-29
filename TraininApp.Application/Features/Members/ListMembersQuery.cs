using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Members;

public sealed record ListMembersQuery(
	int Page = 1,
	int PageSize = 20,
	bool? Active = null,
	bool? ParQSigned = null,
	string? Search = null,
	Guid? HomeUnitId = null) : IQuery<PagedResult<MemberDto>>;
