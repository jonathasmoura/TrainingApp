using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed record FreezeEnrollmentCommand(Guid EnrollmentId) : ICommand<Result<EnrollmentDto>>;

