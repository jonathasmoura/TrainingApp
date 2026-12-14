using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed record GetEnrollmentByIdQuery(Guid Id) : IQuery<Result<EnrollmentDto>>;