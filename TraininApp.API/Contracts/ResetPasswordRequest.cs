using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record ResetPasswordRequest
{
	[Required, EmailAddress]
	public string Email { get; init; } = string.Empty;

	[Required]
	public string Token { get; init; } = string.Empty;

	[Required, MinLength(8), StringLength(100)]
	public string NewPassword { get; init; } = string.Empty;

	[Required, Compare(nameof(NewPassword))]
	public string ConfirmPassword { get; init; } = string.Empty;
}
