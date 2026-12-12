using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class MembersIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task InvalidCpfAndMinorWithoutGuardian_ReturnBadRequest()
	{
		using var client = CreateAdminClient();
		using var invalidCpf = await client.PostAsync("/api/v1/members", Json(MemberJson("11111111111", null, null)));
		Assert.Equal(HttpStatusCode.BadRequest, invalidCpf.StatusCode);
		using var minor = await client.PostAsync("/api/v1/members", Json(MemberJson("52998224725", null, null, "2010-01-01")));
		Assert.Equal(HttpStatusCode.BadRequest, minor.StatusCode);
	}

	[Fact]
	public async Task CreateDuplicateAndListMember_Work()
	{
		var taxId = "52998224725";
		using var client = CreateAdminClient();
		using var created = await client.PostAsync("/api/v1/members", Json(MemberJson(taxId, "Guardian", "15350946056")));
		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		using var duplicate = await client.PostAsync("/api/v1/members", Json(MemberJson(taxId, "Guardian", "15350946056")));
		Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
		using var listClient = CreateAdminClient();
		using var list = await listClient.GetAsync("/api/v1/members?active=true&parQSigned=false&search=Integration&page=1&pageSize=20");
		Assert.Equal(HttpStatusCode.OK, list.StatusCode);
		using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
		Assert.True(document.RootElement.TryGetProperty("items", out _));
	}

	[Fact]
	public async Task MemberCannotUpdateOrSignAnotherMember()
	{
		using var admin = CreateAdminClient();
		using var first = await admin.PostAsync("/api/v1/members", Json(MemberJson("15350946056", "Guardian", "52998224725")));
		using var firstDocument = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
		var firstUserId = firstDocument.RootElement.GetProperty("userId").GetGuid();
		var firstId = firstDocument.RootElement.GetProperty("id").GetGuid();
		using var second = await admin.PostAsync("/api/v1/members", Json(MemberJson("93541134780", "Guardian", "15350946056")));
		using var secondDocument = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
		var secondId = secondDocument.RootElement.GetProperty("id").GetGuid();
		using var member = factory.CreateClient();
		member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("Member", firstUserId));
		using var update = await member.PutAsync($"/api/v1/members/{secondId}", Json("{\"name\":\"Cross Member\",\"taxId\":\"15350946056\",\"birthDate\":\"1990-01-01\",\"parQSigned\":false}"));
		Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
		using var sign = await member.PatchAsync($"/api/v1/members/{secondId}/sign-parq", null);
		Assert.Equal(HttpStatusCode.Forbidden, sign.StatusCode);
		Assert.NotEqual(Guid.Empty, firstId);
	}

	[Fact]
	public async Task ActiveEnrollment_BlocksMemberDeletion()
	{
		var member = new Member(Guid.NewGuid(), "Linked Member", $"ACTIVE-{Guid.NewGuid():N}"[..14], new DateOnly(1990, 1, 1));
		var plan = new Plan($"Member Plan {Guid.NewGuid():N}", 100, 0, 12, 3);
		var enrollment = new Enrollment(member.Id, plan.Id, DateOnly.FromDateTime(DateTime.UtcNow), new DateOnly(2099, 1, 1), 100);
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}
		using var response = await CreateAdminClient().DeleteAsync($"/api/v1/members/{member.Id}");
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	private HttpClient CreateAdminClient()
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("Admin"));
		return client;
	}

	private static string MemberJson(string taxId, string? guardianName, string? guardianTaxId, string birthDate = "1990-01-01") => $"{{\"userName\":\"member-{Guid.NewGuid():N}\",\"email\":\"member-{Guid.NewGuid():N}@example.com\",\"mobilePhone\":\"11999999999\",\"password\":\"Password123!\",\"name\":\"Integration Member\",\"taxId\":\"{taxId}\",\"birthDate\":\"{birthDate}\",\"guardianName\":{JsonValue(guardianName)},\"guardianTaxId\":{JsonValue(guardianTaxId)}}}";
	private static string JsonValue(string? value) => value is null ? "null" : $"\"{value}\"";
	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");
	private static string CreateToken(string role, Guid? userId = null)
	{
		var claims = new[] { new Claim(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()), new Claim("role", role) };
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("TraininApp.API", "TraininApp.Client", claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
	}
}
