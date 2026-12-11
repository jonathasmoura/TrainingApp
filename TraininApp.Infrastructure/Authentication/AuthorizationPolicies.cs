namespace TraininApp.Infrastructure.Authentication;

public static class AuthorizationPolicies
{
	public const string AdminOnly = "AdminOnly";
	public const string AdminOrProfessional = "AdminOrProfessional";
	public const string ProfessionalOrMember = "ProfessionalOrMember";
	public const string AdminOrMember = "AdminOrMember";
	public const string MemberOnly = "MemberOnly";
	public const string AnyRole = "AnyRole";
	public const string AuthenticatedUser = "AuthenticatedUser";
}
