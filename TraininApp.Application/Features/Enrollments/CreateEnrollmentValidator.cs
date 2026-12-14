using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Enrollments;

public sealed class CreateEnrollmentValidator : AbstractValidator<CreateEnrollmentCommand>
{
	public CreateEnrollmentValidator()
	{
		RuleFor(x => x.MemberId)
	.NotEmpty()
	.WithMessage("O MemberId é obrigatório.");

		RuleFor(x => x.PlanId)
			.NotEmpty()
			.WithMessage("O PlanId é obrigatório.");
		RuleFor(x => x.HomeUnitId)
			.Must(id => id is null || id.Value != Guid.Empty)
			.WithMessage("HomeUnitId deve ser um GUID válido e não vazio quando informado.");
	}
}