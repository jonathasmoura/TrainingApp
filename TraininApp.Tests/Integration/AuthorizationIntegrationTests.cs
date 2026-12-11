using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.DependencyInjection;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class AuthorizationIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task AnonymousRequestToProtectedEndpoint_ReturnsProblemDetails401()
	{
		using var client = factory.CreateClient();

		using var response = await client.GetAsync("/api/v1/plans");

		await AssertProblemDetailsAsync(response, HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task AuthenticatedAccount_ExceedingLimit_ReturnsProblemDetails429WithRetryAfter()
	{
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Member, Guid.Parse("11111111-1111-1111-1111-111111111111")));

		using var first = await client.GetAsync("/api/v1/users/me");
		using var second = await client.GetAsync("/api/v1/users/me");
		using var rejected = await client.GetAsync("/api/v1/users/me");

		Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
		await AssertProblemDetailsAsync(rejected, HttpStatusCode.TooManyRequests);
		Assert.NotNull(rejected.Headers.RetryAfter);
	}

	[Fact]
	public async Task AuthenticatedAccounts_HaveIsolatedLimits()
	{
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Member, Guid.Parse("22222222-2222-2222-2222-222222222222")));

		await client.GetAsync("/api/v1/users/me");
		await client.GetAsync("/api/v1/users/me");
		using var blocked = await client.GetAsync("/api/v1/users/me");

		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Member, Guid.Parse("33333333-3333-3333-3333-333333333333")));
		using var otherAccount = await client.GetAsync("/api/v1/users/me");

		Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, otherAccount.StatusCode);
	}

	[Fact]
	public async Task AnonymousLogin_StillUsesIpRateLimit()
	{
		using var client = factory.CreateClient();
		using var content = new StringContent("{\"userName\":\"unknown-user\",\"password\":\"WrongPassword1!\"}", Encoding.UTF8, "application/json");

		for (var attempt = 0; attempt < 5; attempt++)
		{
			using var response = await client.PostAsync("/api/v1/auth/login", content);
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
			content = new StringContent("{\"userName\":\"unknown-user\",\"password\":\"WrongPassword1!\"}", Encoding.UTF8, "application/json");
		}

		using var rejected = await client.PostAsync("/api/v1/auth/login", content);
		Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
		Assert.NotNull(rejected.Headers.RetryAfter);
	}

	[Fact]
	public async Task MemberRequestToAdministrativeEndpoint_ReturnsProblemDetails403()
	{
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Member));
		using var content = new StringContent("{}", Encoding.UTF8, "application/json");

		using var response = await client.PostAsync("/api/v1/plans", content);

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task MemberCannotCreateEnrollmentForAnotherMember()
	{
		var requestedMemberId = await SeedMemberAsync();
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Member));
		using var content = new StringContent($"{{\"memberId\":\"{requestedMemberId}\",\"planId\":\"{Guid.NewGuid()}\",\"startDate\":\"2026-01-01\"}}", Encoding.UTF8, "application/json");

		using var response = await client.PostAsync("/api/v1/enrollments", content);

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task ProfessionalCannotSettleInstallment()
	{
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Professional));

		using var response = await client.PostAsync($"/api/v1/installments/{Guid.NewGuid()}/settle-payment?paymentMethod=Pix", new StringContent(string.Empty));

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task ProfessionalCannotAccessAnotherProfessionalsTimeline()
	{
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Professional));

		using var response = await client.GetAsync($"/api/timeline/professionals/{Guid.NewGuid()}");

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task MemberCannotAccessAnotherMembersData()
	{
		var requestedMemberId = await SeedMemberAsync();
		using var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Member));

		using var response = await client.GetAsync($"/api/v1/members/{requestedMemberId}");

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	private async Task<Guid> SeedMemberAsync()
	{
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
		var user = new ApplicationUser
		{
			UserName = $"member-{Guid.NewGuid():N}",
			Email = $"member-{Guid.NewGuid():N}@example.test",
			FirstName = "Member",
			LastName = "Owner",
			EmailConfirmed = true
		};
		var result = await userManager.CreateAsync(user, "Password1!Password");
		Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
		var member = new TraininApp.Domain.Entities.Member(user.Id, "Other Member", "12345678901", new DateOnly(1990, 1, 1));
		db.Members.Add(member);
		await db.SaveChangesAsync();
		return member.Id;
	}

	private static string CreateToken(string role, Guid? userId = null)
	{
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim("role", role)
		};
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
		var token = new JwtSecurityToken("TraininApp.API", "TraininApp.Client", claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: credentials);
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	private static async Task AssertProblemDetailsAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
	{
		Assert.Equal(expectedStatus, response.StatusCode);
		Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString(), StringComparison.OrdinalIgnoreCase);
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.Equal((int)expectedStatus, document.RootElement.GetProperty("status").GetInt32());
		Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("title").GetString()));
		Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("instance").GetString()));
	}
}
