using FluentValidation;

namespace TraininApp.Application.Features.UnitCheckIns
{
	public sealed class RegisterUnitCheckInCommandValidator : AbstractValidator<RegisterUnitCheckInCommand>
	{
		public RegisterUnitCheckInCommandValidator()
		{
			RuleFor(x => x.UnitId)
				.NotEmpty()
				.WithMessage("O identificador da unidade é obrigatório.");

			RuleFor(x => x.MemberId)
				.NotEmpty()
				.WithMessage("O identificador do membro é obrigatório.");

			RuleFor(x => x.GracePeriodDays)
				.GreaterThanOrEqualTo(0)
				.WithMessage("Os dias de carência não podem ser negativos.");
		}
	}
}
