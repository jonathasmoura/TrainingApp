using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class MemberParQRenewalIntegrationTests : IAsyncLifetime
{
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory factory;

	public MemberParQRenewalIntegrationTests()
	{
		connectionString = $"Data Source=file:parq_{Guid.NewGuid():N}?mode=memory&cache=shared";
		keeperConnection = new SqliteConnection(connectionString);
		keeperConnection.Open();
		factory = new UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory(connectionString);
	}

	public async Task InitializeAsync()
	{
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		await db.Database.EnsureCreatedAsync();
	}

	public async Task DisposeAsync()
	{
		await factory.DisposeAsync();
		await keeperConnection.DisposeAsync();
	}

	[Fact]
	public async Task PostCheckIn_WithExpiredParQ_Returns422WithSpecificCode_AndUnblocksAfterRenewal()
	{
		var seeded = await SeedScenarioAsync(parQSignedAtUtc: DateTime.UtcNow.AddYears(-1).AddDays(-2));

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		var checkInPayload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		// 1. Check-in bloqueado com PAR-Q vencido -> 422 com title = member_parq_invalid
		using (var blockedResponse = await memberClient.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(checkInPayload)))
		{
			await AssertProblemDetailsAsync(blockedResponse, HttpStatusCode.UnprocessableEntity, expectedTitle: "member_parq_invalid");
		}

		// 2. Renovação válida pelo próprio membro -> 204 No Content
		using (var renewResponse = await memberClient.PostAsync($"/api/v1/members/{seeded.MemberId}/par-q/renew", content: null))
		{
			Assert.Equal(HttpStatusCode.NoContent, renewResponse.StatusCode);
		}

		// 3. Novo check-in após renovação -> 201 Created
		using (var allowedResponse = await memberClient.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(checkInPayload)))
		{
			Assert.Equal(HttpStatusCode.Created, allowedResponse.StatusCode);
		}

		// 4. Auditoria na TimelineEntries com identificação do responsável
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();

		var timelineEntry = await db.TimelineEntries.AsNoTracking()
			.SingleOrDefaultAsync(t => t.MemberId == seeded.MemberId && t.EventType == "ParQRenewed");

		Assert.NotNull(timelineEntry);
		Assert.Equal(seeded.MemberId, timelineEntry.RelatedEntityId);
		Assert.Contains(seeded.MemberUserId.ToString(), timelineEntry.Description);
	}

	[Fact]
	public async Task RenewParQ_MemberTryingToRenewAnotherMember_ReturnsForbidden403()
	{
		var victim = await SeedScenarioAsync(parQSignedAtUtc: DateTime.UtcNow.AddYears(-2));
		var attacker = await SeedScenarioAsync(parQSignedAtUtc: DateTime.UtcNow);

		using var attackerClient = CreateClientForRole("Member", attacker.MemberUserId);
		using var response = await attackerClient.PostAsync($"/api/v1/members/{victim.MemberId}/par-q/renew", content: null);

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	private async Task<SeededParQScenario> SeedScenarioAsync(DateTime? parQSignedAtUtc)
	{
		var homeUnit = new AcademyUnit($"HQ-{Guid.NewGuid():N}"[..10], "Unidade Matriz", $"112223330001{Random.Shared.Next(10, 99)}");
		var memberUserId = Guid.CreateVersion7();

		var memberUser = new ApplicationUser
		{
			Id = memberUserId,
			UserName = $"parq-member-{memberUserId:N}",
			NormalizedUserName = $"PARQ-MEMBER-{memberUserId:N}".ToUpperInvariant(),
			Email = $"parq-{memberUserId:N}@example.test",
			NormalizedEmail = $"PARQ-{memberUserId:N}@EXAMPLE.TEST".ToUpperInvariant(),
			FirstName = "Aluno",
			LastName = "ParQ",
			EmailConfirmed = true,
			SecurityStamp = Guid.NewGuid().ToString("N")
		};

		var member = new Member(memberUserId, $"Aluno ParQ {Guid.NewGuid():N}", $"PRQ-{Guid.NewGuid():N}"[..14], new DateOnly(1992, 8, 20), homeUnitId: homeUnit.Id);
		if (parQSignedAtUtc.HasValue)
		{
			member.RenewParQ(parQSignedAtUtc.Value);
		}

		var plan = new Plan($"Plano Mensal {Guid.NewGuid():N}", monthlyBaseAmount: 190m, enrollmentFee: 0m, durationMonths: 3, daysPerWeek: 5, accessScope: EPlanAccessScope.SingleUnit);
		var todayLocal = homeUnit.GetLocalDate(DateTimeOffset.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, homeUnit.Id, todayLocal.AddDays(-10), todayLocal.AddMonths(2), plan.MonthlyBaseAmount);
		enrollment.Installments.Add(new Installment(enrollment.Id, homeUnit.Id, 1, todayLocal.AddDays(10), 190m));

		using var serviceScope = factory.Services.CreateScope();
		var db = serviceScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Users.Add(memberUser);
		db.AcademyUnits.Add(homeUnit);
		db.Members.Add(member);
		db.Plans.Add(plan);
		db.Enrollments.Add(enrollment);
		await db.SaveChangesAsync();

		return new SeededParQScenario(homeUnit.Id, memberUserId, member.Id);
	}

	private HttpClient CreateClientForRole(string role, Guid? userId = null)
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(role, userId));
		return client;
	}

	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");

	private static string CreateToken(string role, Guid? userId = null)
	{
		var claims = new Claim[]
		{
			new(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()),
			new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new("role", role)
		};
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		var token = new JwtSecurityToken(
			issuer: "TraininApp.API",
			audience: "TraininApp.Client",
			claims: claims,
			expires: DateTime.UtcNow.AddMinutes(5),
			signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	private static async Task AssertProblemDetailsAsync(HttpResponseMessage response, HttpStatusCode expectedStatus, string? expectedTitle = null)
	{
		Assert.Equal(expectedStatus, response.StatusCode);
		Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString(), StringComparison.OrdinalIgnoreCase);
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.Equal((int)expectedStatus, document.RootElement.GetProperty("status").GetInt32());

		var title = document.RootElement.GetProperty("title").GetString();
		Assert.False(string.IsNullOrWhiteSpace(title));
		if (expectedTitle is not null)
		{
			Assert.Equal(expectedTitle, title);
		}
	}

	private sealed record SeededParQScenario(Guid HomeUnitId, Guid MemberUserId, Guid MemberId);
}