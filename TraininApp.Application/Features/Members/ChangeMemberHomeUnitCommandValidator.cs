using FluentValidation;

namespace TraininApp.Application.Features.Members;

public sealed class ChangeMemberHomeUnitCommandValidator : AbstractValidator<ChangeMemberHomeUnitCommand>
{
	public ChangeMemberHomeUnitCommandValidator()
	{
		RuleFor(x => x.MemberId)
			.NotEmpty()
			.WithMessage("O identificador do membro é obrigatório.");

		RuleFor(x => x.TargetHomeUnitId)
			.NotEmpty()
			.WithMessage("A unidade de destino é obrigatória.");
	}
}
