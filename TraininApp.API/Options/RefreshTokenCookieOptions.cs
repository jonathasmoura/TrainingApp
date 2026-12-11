using Microsoft.AspNetCore.Http;

namespace TraininApp.API.Options;

public sealed class RefreshTokenCookieOptions
{
	public const string SectionName = "Authentication:RefreshTokenCookie";

	public bool Secure { get; set; } = true;
	public SameSiteMode SameSite { get; set; } = SameSiteMode.Strict;
	public string Path { get; set; } = "/api/v1/auth";
	public int ExpirationDays { get; set; } = 7;
}
