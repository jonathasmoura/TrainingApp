using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.Users;

public sealed record UpdateUserProfileRequest
{
	[StringLength(100)]
	public string? FirstName { get; init; }

	[StringLength(100)]
	public string? LastName { get; init; }

	[Phone, StringLength(30)]
	public string? MobilePhone { get; init; }

	[StringLength(30)]
	public string? AlternatePhone { get; init; }

	public DateOnly? BirthDate { get; init; }

	[StringLength(100)]
	public string? GuardianName { get; init; }

	[StringLength(30)]
	public string? GuardianTaxId { get; init; }
}
