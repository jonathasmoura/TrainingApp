using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record UpdateProfileRequest
{
	[Required, StringLength(100)]
	public string FirstName { get; init; } = string.Empty;

	[Required, StringLength(100)]
	public string LastName { get; init; } = string.Empty;

	[Required, Phone, StringLength(30)]
	public string MobilePhone { get; init; } = string.Empty;

	[StringLength(30)]
	public string? AlternatePhone { get; init; }

	[Required]
	public DateOnly BirthDate { get; init; }

	[StringLength(100)]
	public string? GuardianName { get; init; }

	[StringLength(30)]
	public string? GuardianTaxId { get; init; }
}
