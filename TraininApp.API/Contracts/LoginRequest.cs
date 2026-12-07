using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts;

public sealed record LoginRequest
{
	[Required]
	public string UserName { get; init; } = string.Empty;

	[Required]
	public string Password { get; init; } = string.Empty;
}
