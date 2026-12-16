using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Installments;

public sealed class SettleInstallmentCommandValidator : AbstractValidator<SettleInstallmentCommand>
{
	private static readonly EPaymentMethod[] MemberAllowedMethods =
	[
		EPaymentMethod.Pix,
		EPaymentMethod.CreditCard,
		EPaymentMethod.DebitCard
	];

	public SettleInstallmentCommandValidator()
	{
		RuleFor(x => x.Id)
			.NotEmpty()
			.WithMessage("O identificador da parcela é obrigatório.");

		RuleFor(x => x.IdempotencyKey)
			.NotEmpty()
			.MaximumLength(128)
			.WithMessage("A chave de idempotência deve ter entre 1 e 128 caracteres.");

		RuleFor(x => x.PaymentMethod)
			.IsInEnum()
			.WithMessage("Método de pagamento inválido.");

		RuleFor(x => x.PaymentMethod)
			.Must(method => MemberAllowedMethods.Contains(method))
			.When(x => x.IsMemberSelfService)
			.WithMessage("Alunos podem realizar pagamentos apenas via Pix, Cartão de Crédito ou Cartão de Débito.");
	}
}