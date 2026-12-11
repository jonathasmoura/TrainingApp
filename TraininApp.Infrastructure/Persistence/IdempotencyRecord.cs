namespace TraininApp.Infrastructure.Persistence;

public sealed class IdempotencyRecord
{
	private IdempotencyRecord() { }

	public IdempotencyRecord(string key, string requestFingerprint)
	{
		Key = key;
		RequestFingerprint = requestFingerprint;
		CreatedAtUtc = DateTime.UtcNow;
	}

	public Guid Id { get; private set; } = Guid.NewGuid();
	public string Key { get; private set; } = string.Empty;
	public string RequestFingerprint { get; private set; } = string.Empty;
	public DateTime CreatedAtUtc { get; private set; }
}
