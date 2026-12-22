namespace TraininApp.Application.Dtos;

public sealed record PaymentOutboxDeadLetterDto(
	Guid Id,
	Guid MemberId,
	Guid InstallmentId,
	DateTime CreatedAtUtc,
	DateTime DeadLetteredAtUtc,
	int Attempts,
	string? LastError);
