using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class UnfreezeEnrollmentCommandValidator : AbstractValidator<UnfreezeEnrollmentCommand>
{
	public UnfreezeEnrollmentCommandValidator()
	{
		RuleFor(x => x.EnrollmentId)
			.NotEmpty()
			.WithMessage("O identificador da matrícula é obrigatório.");
	}
}