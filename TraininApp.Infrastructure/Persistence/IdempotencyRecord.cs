namespace TraininApp.Infrastructure.Persistence;

public sealed class IdempotencyRecord
{
	private IdempotencyRecord() { }

	public IdempotencyRecord(
		string key,
		string requestFingerprint,
		DateTime? createdAtUtc = null,
		string? responsePayloadJson = null,
		int statusCode = 200)
	{
		Key = key;
		RequestFingerprint = requestFingerprint;
		CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow;
		ResponsePayloadJson = responsePayloadJson;
		StatusCode = statusCode;
	}

	public Guid Id { get; private set; } = Guid.NewGuid();
	public string Key { get; private set; } = string.Empty;
	public string RequestFingerprint { get; private set; } = string.Empty;
	public string? ResponsePayloadJson { get; private set; }
	public int StatusCode { get; private set; } = 200;
	public DateTime CreatedAtUtc { get; private set; }
}
