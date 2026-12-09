namespace TraininApp.Infrastructure.Persistence;

public sealed class RefreshToken
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public Guid UserId { get; set; }
	public string TokenHash { get; set; } = string.Empty;
	public DateTime CreatedAtUtc { get; set; }
	public DateTime ExpiresAtUtc { get; set; }
	public DateTime? RevokedAtUtc { get; set; }
	public string? RevokedReason { get; set; }
	public byte[] RowVersion { get; set; } = [];
}
