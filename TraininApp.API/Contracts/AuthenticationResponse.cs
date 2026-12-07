namespace TraininApp.API.Contracts;

public sealed record AuthenticationResponse(
	string AccessToken,
	DateTime ExpiresAtUtc,
	string RefreshToken,
	string UserName,
	IReadOnlyCollection<string> Roles);
