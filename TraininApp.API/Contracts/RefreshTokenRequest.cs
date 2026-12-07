using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record RefreshTokenRequest
{
	[Required]
	public string RefreshToken { get; init; } = string.Empty;
}