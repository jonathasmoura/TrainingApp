using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed record CreateEnrollmentCommand(
	Guid MemberId,
	Guid PlanId,
	Guid? HomeUnitId,
	DateOnly? StartDate) : ICommand<Result<EnrollmentDto>>;

