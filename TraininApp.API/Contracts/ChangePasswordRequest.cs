using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record ChangePasswordRequest
{
	[Required]
	public string CurrentPassword { get; init; } = string.Empty;

	[Required, MinLength(8), StringLength(100)]
	public string NewPassword { get; init; } = string.Empty;

	[Required, Compare(nameof(NewPassword))]
	public string ConfirmPassword { get; init; } = string.Empty;
}
