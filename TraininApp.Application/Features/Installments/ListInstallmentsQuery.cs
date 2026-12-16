using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Installments;

public sealed record ListInstallmentsQuery(
	int Page,
	int PageSize,
	Guid? EnrollmentId,
	Guid? MemberId,
	Guid? UnitId,
	EInstallmentStatus? Status,
	DateOnly? DueDateFrom,
	DateOnly? DueDateTo) : IQuery<PagedResult<InstallmentDetailDto>>;
