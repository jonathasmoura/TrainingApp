using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed record SwitchPlanCommand(
	Guid EnrollmentId,
	Guid NewPlanId,
	DateOnly? StartDate = null,
	bool WaiveEnrollmentFee = true) : ICommand<Result<EnrollmentDto>>, IIrreversibleCommand;

