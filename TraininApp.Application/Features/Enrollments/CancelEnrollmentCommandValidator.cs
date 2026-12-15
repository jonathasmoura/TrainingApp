using FluentValidation;

namespace TraininApp.Application.Features.Enrollments;

public sealed class CancelEnrollmentCommandValidator : AbstractValidator<CancelEnrollmentCommand>
{
	public CancelEnrollmentCommandValidator()
	{
		RuleFor(x => x.EnrollmentId)
			.NotEmpty()
			.WithMessage("O identificador da matrícula é obrigatório.");

		RuleFor(x => x.Reason)
			.MaximumLength(500)
			.When(x => !string.IsNullOrWhiteSpace(x.Reason))
			.WithMessage("O motivo do cancelamento deve ter no máximo 500 caracteres.");
	}
}