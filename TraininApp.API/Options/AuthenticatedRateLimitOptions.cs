namespace TraininApp.API.Options;

public sealed class AuthenticatedRateLimitOptions
{
	public const string SectionName = "RateLimiting:Authenticated";

	public int PermitLimit { get; set; } = 100;
	public int WindowSeconds { get; set; } = 60;
}
