namespace TraininApp.Infrastructure.Authentication;

public static class AppRoles
{
	public const string Admin = "Admin";
	public const string Professional = "Professional";
	public const string Member = "Member";

	public static readonly string[] All = [Admin, Professional, Member];
}
