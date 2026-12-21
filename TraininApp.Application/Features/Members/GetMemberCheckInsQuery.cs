using TraininApp.Application.Abstractions;
using TraininApp.Application.Dtos;
using TraininApp.Application.Common;

namespace TraininApp.Application.Features.Members;

public sealed record GetMemberCheckInsQuery(
	Guid MemberId,
	DateTimeOffset? FromUtc = null,
	DateTimeOffset? ToUtc = null,
	int Page = 1,
	int PageSize = 20) : IQuery<Result<PagedResult<MemberCheckInDto>>>;

