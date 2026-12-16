using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Installments;

public sealed class ListInstallmentsQueryHandler(
	IInstallmentReadRepository readRepository) : IQueryHandler<ListInstallmentsQuery, PagedResult<InstallmentDetailDto>>
{
	public Task<PagedResult<InstallmentDetailDto>> Handle(
		ListInstallmentsQuery query,
		CancellationToken cancellationToken)
	{
		var safePage = query.Page < 1 ? 1 : query.Page;
		var safePageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;

		return readRepository.ListAsync(
			safePage,
			safePageSize,
			query.EnrollmentId,
			query.MemberId,
			query.UnitId,
			query.Status,
			query.DueDateFrom,
			query.DueDateTo,
			cancellationToken);
	}
}

