namespace TraininApp.API.Options;

public sealed class RateLimitOptions
{
	public const string SectionName = "RateLimiting:Authentication";
	public const string LoginPolicy = "auth-login";
	public const string RefreshPolicy = "auth-refresh";
	public const string RegisterPolicy = "auth-register";
	public const string ForgotPasswordPolicy = "auth-forgot-password";

	public int LoginPermitLimit { get; set; } = 5;
	public int RefreshPermitLimit { get; set; } = 10;
	public int RegisterPermitLimit { get; set; } = 5;
	public int ForgotPasswordPermitLimit { get; set; } = 3;
	public int WindowSeconds { get; set; } = 60;
}
