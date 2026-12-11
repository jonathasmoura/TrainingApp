namespace TraininApp.Infrastructure.Authentication;

public sealed class AdminSeedOptions
{
	public const string SectionName = "AdminSeed";

	public string UserName { get; set; } = string.Empty;
	public string Email { get; set; } = string.Empty;
	public string Password { get; set; } = string.Empty;
	public string FirstName { get; set; } = string.Empty;
	public string LastName { get; set; } = string.Empty;

	public bool IsConfigured =>
		!string.IsNullOrWhiteSpace(UserName) ||
		!string.IsNullOrWhiteSpace(Email) ||
		!string.IsNullOrWhiteSpace(Password) ||
		!string.IsNullOrWhiteSpace(FirstName) ||
		!string.IsNullOrWhiteSpace(LastName);
}
