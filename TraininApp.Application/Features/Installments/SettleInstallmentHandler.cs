using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Installments;

public sealed class SettleInstallmentHandler(IInstallmentRepository installments, IEnrollmentDomainService service, ITimelineService timelineService, IPaymentOutboxWriter outbox, IIdempotencyService idempotency) : ICommandHandler<SettleInstallmentCommand, Result>
{
	public Task<Result> Handle(SettleInstallmentCommand command, CancellationToken cancellationToken)
	{
		var fingerprintSource = $"{command.Id:N}:{((int)command.PaymentMethod).ToString(CultureInfo.InvariantCulture)}";
		var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprintSource)));
		return idempotency.ExecuteAsync(command.IdempotencyKey, fingerprint, ct => SettleAsync(command, ct), cancellationToken);
	}

	private async Task<Result> SettleAsync(SettleInstallmentCommand command, CancellationToken cancellationToken)
	{
		var installment = await installments.GetWithEnrollmentAsync(command.Id, cancellationToken);
		if (installment is null) return Result.Failure("not_found", "Installment not found.");

		service.SettleInstallment(installment, command.PaymentMethod);
		await timelineService.AddInstallmentPaidAsync(installment.Enrollment.MemberId, installment.Id, cancellationToken);
		outbox.AddPaymentNotification(installment.Enrollment.MemberId, installment.Id);
		return Result.Success();
	}
}

