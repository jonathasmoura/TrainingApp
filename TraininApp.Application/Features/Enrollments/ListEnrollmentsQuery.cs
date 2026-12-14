using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Enrollments;

public sealed record ListEnrollmentsQuery(
	int Page,
	int PageSize,
	Guid? MemberId = null,
	Guid? HomeUnitId = null,
	EEnrollmentStatus? Status = null) : IQuery<PagedResult<EnrollmentSummaryDto>>;