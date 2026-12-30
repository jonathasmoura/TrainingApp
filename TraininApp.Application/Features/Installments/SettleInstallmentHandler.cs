using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Installments;

public sealed class SettleInstallmentHandler(
	IInstallmentRepository installmentRepository,
	IInstallmentReadRepository installmentReadRepository,
	IEnrollmentDomainService enrollmentDomainService,
	IIdempotencyService idempotencyService,
	ITimelineService timelineService,
	IPaymentOutboxWriter paymentOutboxWriter,
	TimeProvider timeProvider) : ICommandHandler<SettleInstallmentCommand, Result<InstallmentDetailDto>>
{
	public Task<Result<InstallmentDetailDto>> Handle(
		SettleInstallmentCommand command,
		CancellationToken cancellationToken)
	{
		var fingerprint = BuildFingerprint(command);
		var commitTimeout = ((IIrreversibleCommand)command).CommitTimeout;

		return idempotencyService.ExecuteAsync(
			command.IdempotencyKey.Trim(),
			fingerprint,
			async ct =>
			{
				// Fase 1: Carrega agregado e valida elegibilidade no domínio antes de consultar projeção de leitura
				var installment = await installmentRepository.GetWithEnrollmentAsync(command.Id, ct);
				if (installment is null)
					return Result<InstallmentDetailDto>.Failure("Installment.NotFound", "Parcela não encontrada.");

				var paidAtUtc = timeProvider.GetUtcNow().UtcDateTime;

				try
				{
					enrollmentDomainService.SettleInstallment(installment, command.PaymentMethod, paidAtUtc);
				}
				catch (DomainException ex)
				{
					return Result<InstallmentDetailDto>.Failure("payment_conflict", ex.Message);
				}

				var detail = await installmentReadRepository.GetDetailByIdAsync(command.Id, ct);
				if (detail is null)
					return Result<InstallmentDetailDto>.Failure("Installment.NotFound", "Parcela não encontrada.");

				// Ponto de não retorno atingido: mutação de domínio validada; efeitos colaterais locais
				// seguem com janela controlada pela aplicação, isolada de desconexão HTTP.
				using var commitCts = IrreversibleOperationPolicy.CreateCommitTokenSource(commitTimeout);

				await timelineService.AddInstallmentPaidAsync(installment.Enrollment.MemberId, installment.Id, commitCts.Token);
				paymentOutboxWriter.AddPaymentNotification(installment.Enrollment.MemberId, installment.Id);

				var settledSnapshot = detail with
				{
					UnitId = installment.UnitId,
					PaymentDate = paidAtUtc,
					PaymentMethod = command.PaymentMethod,
					Status = installment.Status
				};

				return Result<InstallmentDetailDto>.Success(settledSnapshot);
			},
			cancellationToken);
	}

	private static string BuildFingerprint(SettleInstallmentCommand command)
	{
		var raw = $"settle:installment={command.Id:D}|method={(int)command.PaymentMethod}";
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
		return Convert.ToHexString(hash);
	}
}

