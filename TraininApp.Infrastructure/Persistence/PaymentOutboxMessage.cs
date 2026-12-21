namespace TraininApp.Infrastructure.Persistence;

public sealed class PaymentOutboxMessage
{
	private PaymentOutboxMessage() { }

	public PaymentOutboxMessage(Guid memberId, Guid installmentId)
	{
		Id = Guid.NewGuid();
		MemberId = memberId;
		InstallmentId = installmentId;
		CreatedAtUtc = DateTime.UtcNow;
	}

	public Guid Id { get; private set; }
	public Guid MemberId { get; private set; }
	public Guid InstallmentId { get; private set; }
	public DateTime CreatedAtUtc { get; private set; }
	public DateTime? ClaimedAtUtc { get; private set; }
	public DateTime? ProcessedAtUtc { get; private set; }
	public DateTime? DeadLetteredAtUtc { get; private set; }
	public DateTime? NextAttemptAtUtc { get; private set; }
	public int Attempts { get; private set; }
	public string? LastError { get; private set; }
	public byte[] RowVersion { get; private set; } = [];

	public void Claim(DateTime claimedAtUtc)
	{
		ClaimedAtUtc = claimedAtUtc;
		NextAttemptAtUtc = null;
		Attempts++;
	}

	public void MarkProcessed(DateTime processedAtUtc)
	{
		ClaimedAtUtc = null;
		ProcessedAtUtc = processedAtUtc;
		DeadLetteredAtUtc = null;
		NextAttemptAtUtc = null;
		LastError = null;
	}

	public void MarkFailed(string error, DateTime nextAttemptAtUtc)
	{
		ClaimedAtUtc = null;
		NextAttemptAtUtc = nextAttemptAtUtc;
		LastError = error;
	}

	public void MarkDeadLettered(string error, DateTime deadLetteredAtUtc)
	{
		ClaimedAtUtc = null;
		DeadLetteredAtUtc = deadLetteredAtUtc;
		NextAttemptAtUtc = null;
		LastError = error;
	}

	public void RequeueFromDeadLetter()
	{
		if (DeadLetteredAtUtc is null)
			return;

		DeadLetteredAtUtc = null;
		ClaimedAtUtc = null;
		NextAttemptAtUtc = null;
		Attempts = 0;
		LastError = null;
	}
}
