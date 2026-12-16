using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Installments
{
	public sealed record SettleInstallmentRequest(EPaymentMethod PaymentMethod);
}
