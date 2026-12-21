using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed record CancelEnrollmentCommand(Guid EnrollmentId, string? Reason = null)
	: ICommand<Result<EnrollmentDto>>, IIrreversibleCommand;

