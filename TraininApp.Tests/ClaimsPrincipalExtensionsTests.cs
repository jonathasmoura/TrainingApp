using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using TraininApp.API.Extensions;
using Xunit;

namespace TraininApp.Tests;

public sealed class ClaimsPrincipalExtensionsTests
{
	private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

	[Fact]
	public void TryGetUserId_ReadsJwtSubjectClaim()
	{
		var principal = new ClaimsPrincipal(new ClaimsIdentity([
			new Claim(JwtRegisteredClaimNames.Sub, UserId.ToString())
		], "Bearer"));

		Assert.True(principal.TryGetUserId(out var userId));
		Assert.Equal(UserId, userId);
	}

	[Fact]
	public void TryGetUserId_FallsBackToNameIdentifier()
	{
		var principal = new ClaimsPrincipal(new ClaimsIdentity([
			new Claim(ClaimTypes.NameIdentifier, UserId.ToString())
		], "Bearer"));

		Assert.True(principal.TryGetUserId(out var userId));
		Assert.Equal(UserId, userId);
	}
}
