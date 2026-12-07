using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record ForgotPasswordRequest
{
	[Required, EmailAddress]
	public string Email { get; init; } = string.Empty;
}
