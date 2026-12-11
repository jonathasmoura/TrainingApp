namespace TraininApp.Application.Common;

public static class RefreshTokenRevocationReasons
{
	public const string Rotated = "Rotated";
	public const string ReuseDetected = "ReuseDetected";
	public const string Logout = "Logout";
	public const string PasswordChanged = "PasswordChanged";
}
