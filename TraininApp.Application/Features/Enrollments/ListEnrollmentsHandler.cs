using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class ListEnrollmentsHandler(IEnrollmentRepository repository)
	: IQueryHandler<ListEnrollmentsQuery, PagedResult<EnrollmentSummaryDto>>
{
	public Task<PagedResult<EnrollmentSummaryDto>> Handle(ListEnrollmentsQuery query, CancellationToken cancellationToken)
	{
		var page = query.Page < 1 ? 1 : query.Page;
		var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;
		return repository.ListPagedAsync(page, pageSize, query.MemberId, query.HomeUnitId, query.Status, cancellationToken);
	}
}