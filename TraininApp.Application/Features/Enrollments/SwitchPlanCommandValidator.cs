using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed class SwitchPlanCommandValidator : AbstractValidator<SwitchPlanCommand>
{
	public SwitchPlanCommandValidator()
	{
		RuleFor(x => x.EnrollmentId)
			.NotEmpty()
			.WithMessage("O identificador da matrícula é obrigatório.");

		RuleFor(x => x.NewPlanId)
			.NotEmpty()
			.WithMessage("O identificador do novo plano é obrigatório.");
	}
}