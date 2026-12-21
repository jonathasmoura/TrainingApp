using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Installments;

public sealed record SettleInstallmentCommand(
	Guid Id,
	EPaymentMethod PaymentMethod,
	string IdempotencyKey,
	bool IsMemberSelfService = false) : ICommand<Result<InstallmentDetailDto>>, IIrreversibleCommand;

