using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class ProfessionalsIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task InvalidCpf_ReturnsBadRequest()
	{
		using var response = await CreateAdminClient().PostAsync("/api/v1/professionals", Json($"{{\"userName\":\"invalid-{Guid.NewGuid():N}\",\"email\":\"invalid-{Guid.NewGuid():N}@example.com\",\"mobilePhone\":\"11999999999\",\"password\":\"Password123!\",\"name\":\"Invalid CPF\",\"taxId\":\"11111111111\",\"licenseNumber\":\"{License()}\",\"licenseExpirationDate\":\"2099-01-01\",\"specialty\":\"Strength\"}}"));
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task DuplicateTaxIdAndLicense_ReturnConflict()
	{
		var taxId = "52998224725";
		var license = License();
		var firstPayload = ProfessionalJson($"first-{Guid.NewGuid():N}", taxId, license, "Strength");
		using var first = await CreateAdminClient().PostAsync("/api/v1/professionals", Json(firstPayload));
		Assert.Equal(HttpStatusCode.OK, first.StatusCode);
		using var duplicateTax = await CreateAdminClient().PostAsync("/api/v1/professionals", Json(ProfessionalJson($"tax-{Guid.NewGuid():N}", taxId, License(), "Cardio")));
		Assert.Equal(HttpStatusCode.Conflict, duplicateTax.StatusCode);
		using var duplicateLicense = await CreateAdminClient().PostAsync("/api/v1/professionals", Json(ProfessionalJson($"license-{Guid.NewGuid():N}", "15350946056", license, "Cardio")));
		Assert.Equal(HttpStatusCode.Conflict, duplicateLicense.StatusCode);
	}

	[Fact]
	public async Task ProfessionalLifecycleListFiltersAndLogin_Work()
	{
		var userName = $"professional-{Guid.NewGuid():N}";
		var payload = ProfessionalJson(userName, "93541134780", License(), "Physiotherapy");
		using var create = await CreateAdminClient().PostAsync("/api/v1/professionals", Json(payload));
		Assert.Equal(HttpStatusCode.OK, create.StatusCode);
		using var document = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
		var id = document.RootElement.GetProperty("id").GetGuid();
		var userId = document.RootElement.GetProperty("userId").GetGuid();
		using var login = await factory.CreateClient().PostAsync("/api/v1/auth/login", Json($"{{\"userName\":\"{userName}\",\"password\":\"Password123!\"}}"));
		Assert.Equal(HttpStatusCode.OK, login.StatusCode);
		using var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
		Assert.Contains("Professional", loginDocument.RootElement.GetProperty("roles").EnumerateArray().Select(x => x.GetString()));
		using var get = await CreateAdminClient().GetAsync($"/api/v1/professionals/{id}");
		Assert.Equal(HttpStatusCode.OK, get.StatusCode);
		using var deactivate = await CreateAdminClient().PatchAsync($"/api/v1/professionals/{id}/deactivate", null);
		Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
		using var filtered = await CreateAdminClient().GetAsync("/api/v1/professionals?active=false&specialty=physio&page=1&pageSize=20");
		Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
		using var update = await CreateAdminClient().PutAsync($"/api/v1/professionals/{id}", Json("{\"name\":\"Updated Professional\",\"licenseExpirationDate\":\"2099-01-01\",\"status\":1,\"specialty\":\"Rehabilitation\"}"));
		Assert.Equal(HttpStatusCode.OK, update.StatusCode);
		using var activate = await CreateAdminClient().PatchAsync($"/api/v1/professionals/{id}/activate", null);
		Assert.Equal(HttpStatusCode.NoContent, activate.StatusCode);
		Assert.NotEqual(Guid.Empty, userId);
		using var delete = await CreateAdminClient().DeleteAsync($"/api/v1/professionals/{id}");
		Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
	}

	[Fact]
	public async Task ActiveWorkoutPlan_BlocksProfessionalDeletion()
	{
		var professional = new Professional(Guid.NewGuid(), $"Linked Professional {Guid.NewGuid():N}", "15350946056", License(), new DateOnly(2099, 1, 1), "Strength");
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Professionals.Add(professional);
			db.WorkoutPlans.Add(new WorkoutPlan(Guid.NewGuid(), professional.Id, "Goal", DateOnly.FromDateTime(DateTime.UtcNow), new DateOnly(2099, 1, 1)));
			await db.SaveChangesAsync();
		}
		using var response = await CreateAdminClient().DeleteAsync($"/api/v1/professionals/{professional.Id}");
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	private HttpClient CreateAdminClient()
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
		return client;
	}

	private static string ProfessionalJson(string userName, string taxId, string licenseNumber, string specialty) => $"{{\"userName\":\"{userName}\",\"email\":\"{userName}@example.com\",\"mobilePhone\":\"11999999999\",\"password\":\"Password123!\",\"name\":\"Integration Professional\",\"taxId\":\"{taxId}\",\"licenseNumber\":\"{licenseNumber}\",\"licenseExpirationDate\":\"2099-01-01\",\"specialty\":\"{specialty}\"}}";
	private static string License() => $"CREF-{Guid.NewGuid():N}"[..12];
	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");

	private static string CreateToken()
	{
		var claims = new[] { new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()), new Claim("role", "Admin") };
		var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("TraininApp.API", "TraininApp.Client", claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new Microsoft.IdentityModel.Tokens.SigningCredentials(key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)));
	}
}
