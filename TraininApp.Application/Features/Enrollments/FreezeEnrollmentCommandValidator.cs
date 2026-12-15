using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed class FreezeEnrollmentCommandValidator : AbstractValidator<FreezeEnrollmentCommand>
{
	public FreezeEnrollmentCommandValidator()
	{
		RuleFor(x => x.EnrollmentId)
			.NotEmpty()
			.WithMessage("O identificador da matrícula é obrigatório.");
	}
}