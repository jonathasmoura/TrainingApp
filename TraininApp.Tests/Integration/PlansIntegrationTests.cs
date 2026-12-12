using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.DependencyInjection;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using System.Security.Claims;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class PlansIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task CreateWithInvalidMonthlyAmount_ReturnsBadRequest()
	{
		using var client = CreateAdminClient();
		using var response = await client.PostAsync("/api/v1/plans", Json("{\"name\":\"Invalid\",\"monthlyBaseAmount\":0,\"enrollmentFee\":0,\"durationMonths\":1,\"daysPerWeek\":1}"));
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task DeleteWithActiveEnrollment_ReturnsConflict()
	{
		var planId = Guid.CreateVersion7();
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var plan = new Plan("Plan With Enrollment", 100, 0, 3, 3);
			planId = plan.Id;
			db.Plans.Add(plan);
			db.Enrollments.Add(new Enrollment(Guid.CreateVersion7(), plan.Id, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(3)), 100));
			await db.SaveChangesAsync();
		}

		using var client = CreateAdminClient();
		using var response = await client.DeleteAsync($"/api/v1/plans/{planId}");
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task PlanCrudAndActivationLifecycle_Works()
	{
		using var client = CreateAdminClient();
		using var create = await client.PostAsync("/api/v1/plans", Json("{\"name\":\"Integration Plan\",\"monthlyBaseAmount\":100,\"enrollmentFee\":10,\"durationMonths\":3,\"daysPerWeek\":3}"));
		Assert.Equal(HttpStatusCode.OK, create.StatusCode);
		using var document = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
		var id = document.RootElement.GetProperty("id").GetGuid();
		SetAdmin(client);
		using var deactivate = await client.PatchAsync($"/api/v1/plans/{id}/deactivate", null);
		Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
		SetAdmin(client);
		using var list = await client.GetAsync("/api/v1/plans?active=false&page=1&pageSize=20");
		Assert.Equal(HttpStatusCode.OK, list.StatusCode);
		SetAdmin(client);
		using var activate = await client.PatchAsync($"/api/v1/plans/{id}/activate", null);
		Assert.Equal(HttpStatusCode.NoContent, activate.StatusCode);
		SetAdmin(client);
		using var delete = await client.DeleteAsync($"/api/v1/plans/{id}");
		Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
	}

	private HttpClient CreateAdminClient()
	{
		var client = factory.CreateClient();
		SetAdmin(client);
		return client;
	}

	private static void SetAdmin(HttpClient client) => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());

	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");

	private static string CreateToken()
	{
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim("role", "Admin")
		};
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		var token = new JwtSecurityToken("TraininApp.API", "TraininApp.Client", claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
		return new JwtSecurityTokenHandler().WriteToken(token);
	}
}
