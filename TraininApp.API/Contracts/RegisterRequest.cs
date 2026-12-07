using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record RegisterRequest
{
	[Required, StringLength(50)]
	public string UserName { get; init; } = string.Empty;

	[Required, StringLength(100)]
	public string FirstName { get; init; } = string.Empty;

	[Required, StringLength(100)]
	public string LastName { get; init; } = string.Empty;

	[Required, EmailAddress, StringLength(256)]
	public string Email { get; init; } = string.Empty;

	[Required, Phone, StringLength(30)]
	public string MobilePhone { get; init; } = string.Empty;

	[StringLength(30)]
	public string? AlternatePhone { get; init; }

	[Required, MinLength(8), StringLength(100)]
	public string Password { get; init; } = string.Empty;

	[Required, Compare(nameof(Password))]
	public string ConfirmPassword { get; init; } = string.Empty;

	[Required, StringLength(30)]
	public string TaxId { get; init; } = string.Empty;

	[Required]
	public DateOnly BirthDate { get; init; }

	[StringLength(100)]
	public string? GuardianName { get; init; }

	[StringLength(30)]
	public string? GuardianTaxId { get; init; }
}
