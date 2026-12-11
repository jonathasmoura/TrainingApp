namespace TraininApp.Application.DTOs;

public sealed record AuthenticationResult(string AccessToken, DateTime ExpiresAtUtc, string RefreshToken, string UserName, IReadOnlyCollection<string> Roles);
