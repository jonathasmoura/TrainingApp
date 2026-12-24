using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class MemberCheckInsHistoryTests(CustomWebApplicationFactory factory)
	: IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task GetMemberCheckIns_AsOwnerMember_ReturnsPagedHistoryWithUnitAndDateFilters()
	{
		var seeded = await SeedMemberWithCheckInsAsync();
		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);

		var fromUtc = Uri.EscapeDataString(seeded.SecondCheckInUtc.AddMinutes(-5).ToString("O"));
		var toUtc = Uri.EscapeDataString(seeded.SecondCheckInUtc.AddMinutes(5).ToString("O"));

		using var response = await memberClient.GetAsync(
			$"/api/v1/members/{seeded.MemberId}/check-ins?page=1&pageSize=10&fromUtc={fromUtc}&toUtc={toUtc}");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var root = doc.RootElement;
		Assert.Equal(1, root.GetProperty("totalItems").GetInt32());
		Assert.Equal(1, root.GetProperty("page").GetInt32());
		Assert.Equal(10, root.GetProperty("pageSize").GetInt32());

		var item = root.GetProperty("items").EnumerateArray().Single();
		Assert.Equal(seeded.SecondCheckInId, item.GetProperty("id").GetGuid());
		Assert.Equal(seeded.MemberId, item.GetProperty("memberId").GetGuid());
		Assert.Equal(seeded.EnrollmentId, item.GetProperty("enrollmentId").GetGuid());
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, item.GetProperty("unitId").GetGuid());
		Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("unitName").GetString()));
		Assert.Equal(JsonValueKind.String, item.GetProperty("localDate").ValueKind);
		Assert.Equal(JsonValueKind.String, item.GetProperty("checkedInAtUtc").ValueKind);
	}

	[Fact]
	public async Task GetMemberCheckIns_EnforcesAntiIdorForOtherMemberAndAllowsAdminAndProfessional()
	{
		var victim = await SeedMemberWithCheckInsAsync();
		var attacker = await SeedMemberWithCheckInsAsync();

		using var attackerClient = CreateClientForRole("Member", attacker.MemberUserId);
		using var forbiddenResponse = await attackerClient.GetAsync($"/api/v1/members/{victim.MemberId}/check-ins");
		Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

		using var adminClient = CreateClientForRole("Admin");
		using var adminResponse = await adminClient.GetAsync($"/api/v1/members/{victim.MemberId}/check-ins?page=1&pageSize=20");
		Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);

		using var adminDoc = JsonDocument.Parse(await adminResponse.Content.ReadAsStringAsync());
		Assert.Equal(2, adminDoc.RootElement.GetProperty("totalItems").GetInt32());

		using var professionalClient = CreateClientForRole("Professional");
		using var profResponse = await professionalClient.GetAsync($"/api/v1/members/{victim.MemberId}/check-ins?page=1&pageSize=20");
		Assert.Equal(HttpStatusCode.OK, profResponse.StatusCode);
	}

	[Fact]
	public async Task GetMemberCheckIns_WhenFromUtcGreaterThanToUtc_ReturnsBadRequest()
	{
		var seeded = await SeedMemberWithCheckInsAsync();
		using var adminClient = CreateClientForRole("Admin");

		var fromUtc = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("O"));
		var toUtc = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-2).ToString("O"));

		using var response = await adminClient.GetAsync(
			$"/api/v1/members/{seeded.MemberId}/check-ins?fromUtc={fromUtc}&toUtc={toUtc}");

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	private async Task<SeededMemberCheckIns> SeedMemberWithCheckInsAsync()
	{
		var memberUserId = Guid.CreateVersion7();
		var member = new Member(memberUserId, $"Aluno CheckIn {Guid.NewGuid():N}", $"CHK-{Guid.NewGuid():N}"[..14], new DateOnly(1995, 4, 10));
		member.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano CheckIn {Guid.NewGuid():N}", monthlyBaseAmount: 150m, enrollmentFee: 0m, durationMonths: 1, daysPerWeek: 5);
		var firstUtc = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
		var secondUtc = new DateTimeOffset(2026, 12, 15, 14, 30, 0, TimeSpan.Zero);

		var enrollment = new Enrollment(
			member.Id,
			plan.Id,
			AcademyUnit.DefaultHeadquartersId,
			DateOnly.FromDateTime(firstUtc.UtcDateTime),
			DateOnly.FromDateTime(firstUtc.UtcDateTime).AddMonths(1),
			plan.MonthlyBaseAmount);

		var checkIn1 = new UnitCheckIn(
			AcademyUnit.DefaultHeadquartersId,
			member.Id,
			enrollment.Id,
			firstUtc,
			DateOnly.FromDateTime(firstUtc.UtcDateTime),
			null);

		var checkIn2 = new UnitCheckIn(
			AcademyUnit.DefaultHeadquartersId,
			member.Id,
			enrollment.Id,
			secondUtc,
			DateOnly.FromDateTime(secondUtc.UtcDateTime),
			null);

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Members.Add(member);
		db.Plans.Add(plan);
		db.Enrollments.Add(enrollment);
		db.UnitCheckIns.AddRange(checkIn1, checkIn2);
		await db.SaveChangesAsync();

		return new SeededMemberCheckIns(memberUserId, member.Id, enrollment.Id, checkIn2.Id, secondUtc);
	}

	private HttpClient CreateClientForRole(string role, Guid? userId = null)
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(role, userId));
		return client;
	}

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

	private sealed record SeededMemberCheckIns(
		Guid MemberUserId,
		Guid MemberId,
		Guid EnrollmentId,
		Guid SecondCheckInId,
		DateTimeOffset SecondCheckInUtc);
}