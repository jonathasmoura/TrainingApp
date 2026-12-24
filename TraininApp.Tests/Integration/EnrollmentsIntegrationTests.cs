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

public sealed class EnrollmentsIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task CreateEnrollment_GeneratesInstallmentsWithFeeOnFirstAndTimelineEntry()
	{
		var memberUserId = Guid.CreateVersion7();
		var member = new Member(memberUserId, "Aluno Matriculado", $"ENR-{Guid.NewGuid():N}"[..14], new DateOnly(1995, 5, 10));
		member.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano Semestral {Guid.NewGuid():N}", monthlyBaseAmount: 200m, enrollmentFee: 50m, durationMonths: 6, daysPerWeek: 5);
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			await db.SaveChangesAsync();
		}

		using var memberClient = CreateClientForRole("Member", memberUserId);
		var payload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			planId = plan.Id,
			startDate = startDate.ToString("yyyy-MM-dd")
		});

		using var createResponse = await memberClient.PostAsync("/api/v1/enrollments", Json(payload));
		Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

		using var doc = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
		var root = doc.RootElement;
		var enrollmentId = root.GetProperty("id").GetGuid();
		Assert.NotEqual(Guid.Empty, enrollmentId);
		Assert.Equal(member.Id, root.GetProperty("memberId").GetGuid());
		Assert.Equal(plan.Id, root.GetProperty("planId").GetGuid());
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, root.GetProperty("homeUnitId").GetGuid());
		Assert.Equal(startDate.AddMonths(6).ToString("yyyy-MM-dd"), root.GetProperty("endDate").GetString());

		var installments = root.GetProperty("installments").EnumerateArray().ToList();
		Assert.Equal(6, installments.Count);
		Assert.Equal(250m, installments[0].GetProperty("amount").GetDecimal());
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, installments[0].GetProperty("unitId").GetGuid());
		Assert.All(installments.Skip(1), item => Assert.Equal(200m, item.GetProperty("amount").GetDecimal()));

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var hasTimelineEvent = await db.TimelineEntries
	.AnyAsync(t => t.MemberId == member.Id
		&& t.RelatedEntityId == enrollmentId
		&& t.RelatedEntityType == "Enrollment"
		&& t.EventType == "EnrollmentCreated");
			Assert.True(hasTimelineEvent);
		}
	}

	[Fact]
	public async Task CreateSecondOngoingEnrollmentForSameMember_ReturnsConflict()
	{
		var member = new Member(Guid.CreateVersion7(), "Aluno Duplicado", $"DUP-{Guid.NewGuid():N}"[..14], new DateOnly(1992, 3, 15));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Mensal {Guid.NewGuid():N}", 150m, 0m, 1, 3);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			await db.SaveChangesAsync();
		}

		using var adminClient = CreateClientForRole("Admin");
		var payload = JsonSerializer.Serialize(new { memberId = member.Id, planId = plan.Id });

		using var first = await adminClient.PostAsync("/api/v1/enrollments", Json(payload));
		Assert.Equal(HttpStatusCode.Created, first.StatusCode);

		using var second = await adminClient.PostAsync("/api/v1/enrollments", Json(payload));
		Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
	}

	[Fact]
	public async Task CreateEnrollmentWithoutParQOrMinorWithoutGuardian_ReturnsConflict()
	{
		var noParQMember = new Member(Guid.CreateVersion7(), "Sem ParQ", $"NPQ-{Guid.NewGuid():N}"[..14], new DateOnly(1990, 1, 1));
		var minorBirthDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-16));
		var minorNoGuardian = new Member(Guid.CreateVersion7(), "Menor Sem Responsavel", $"MNR-{Guid.NewGuid():N}"[..14], minorBirthDate);
		minorNoGuardian.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano Regra {Guid.NewGuid():N}", 120m, 0m, 1, 3);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.AddRange(noParQMember, minorNoGuardian);
			db.Plans.Add(plan);
			await db.SaveChangesAsync();
		}

		using var adminClient = CreateClientForRole("Admin");

		var payloadNoParQ = JsonSerializer.Serialize(new { memberId = noParQMember.Id, planId = plan.Id });
		using var responseNoParQ = await adminClient.PostAsync("/api/v1/enrollments", Json(payloadNoParQ));
		Assert.Equal(HttpStatusCode.Conflict, responseNoParQ.StatusCode);

		var payloadMinor = JsonSerializer.Serialize(new { memberId = minorNoGuardian.Id, planId = plan.Id });
		using var responseMinor = await adminClient.PostAsync("/api/v1/enrollments", Json(payloadMinor));
		Assert.Equal(HttpStatusCode.Conflict, responseMinor.StatusCode);
	}

	[Fact]
	public async Task MemberCannotCreateOrViewEnrollmentOfAnotherMember_ReturnsForbidden()
	{
		var memberAUserId = Guid.CreateVersion7();
		var memberA = new Member(memberAUserId, "Aluno A", $"MRA-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 8, 20));
		memberA.SignParQ(DateTime.UtcNow);

		var memberB = new Member(Guid.CreateVersion7(), "Aluno B", $"MRB-{Guid.NewGuid():N}"[..14], new DateOnly(1993, 4, 12));
		memberB.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano IDOR {Guid.NewGuid():N}", 180m, 0m, 3, 5);
		var enrollmentB = new Enrollment(memberB.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(3)), 180m);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.AddRange(memberA, memberB);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollmentB);
			await db.SaveChangesAsync();
		}

		using var clientA = CreateClientForRole("Member", memberAUserId);

		var createForOtherPayload = JsonSerializer.Serialize(new { memberId = memberB.Id, planId = plan.Id });
		using var forbiddenCreate = await clientA.PostAsync("/api/v1/enrollments", Json(createForOtherPayload));
		Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreate.StatusCode);

		using var forbiddenGet = await clientA.GetAsync($"/api/v1/enrollments/{enrollmentB.Id}");
		Assert.Equal(HttpStatusCode.Forbidden, forbiddenGet.StatusCode);
	}

	[Fact]
	public async Task MemberCannotListEnrollmentsFilteringByAnotherMember_ReturnsForbidden()
	{
		var memberAUserId = Guid.CreateVersion7();
		var memberA = new Member(memberAUserId, "Aluno Lista A", $"MLA-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 8, 20));
		var memberB = new Member(Guid.CreateVersion7(), "Aluno Lista B", $"MLB-{Guid.NewGuid():N}"[..14], new DateOnly(1993, 4, 12));

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.AddRange(memberA, memberB);
			await db.SaveChangesAsync();
		}

		using var clientA = CreateClientForRole("Member", memberAUserId);
		using var forbiddenList = await clientA.GetAsync($"/api/v1/enrollments?memberId={memberB.Id}");
		Assert.Equal(HttpStatusCode.Forbidden, forbiddenList.StatusCode);
	}

	[Fact]
	public async Task GetAndListEnrollments_ReturnsPagedResultsAndDetails()
	{
		var memberUserId = Guid.CreateVersion7();
		var member = new Member(memberUserId, "Aluno Consulta", $"LST-{Guid.NewGuid():N}"[..14], new DateOnly(1991, 2, 10));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Lista {Guid.NewGuid():N}", 210m, 20m, 2, 4);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			await db.SaveChangesAsync();
		}

		using var adminClient = CreateClientForRole("Admin");
		var createPayload = JsonSerializer.Serialize(new { memberId = member.Id, planId = plan.Id });
		using var createResponse = await adminClient.PostAsync("/api/v1/enrollments", Json(createPayload));
		Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

		using var createdDoc = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
		var enrollmentId = createdDoc.RootElement.GetProperty("id").GetGuid();

		using var memberClient = CreateClientForRole("Member", memberUserId);

		using var getByIdResponse = await memberClient.GetAsync($"/api/v1/enrollments/{enrollmentId}");
		Assert.Equal(HttpStatusCode.OK, getByIdResponse.StatusCode);

		using var listResponse = await memberClient.GetAsync("/api/v1/enrollments?page=1&pageSize=10");
		Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

		using var listDoc = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
		var items = listDoc.RootElement.GetProperty("items").EnumerateArray().ToList();
		Assert.Single(items);
		Assert.Equal(enrollmentId, items[0].GetProperty("id").GetGuid());
		Assert.Equal(2, items[0].GetProperty("totalInstallments").GetInt32());
		Assert.Equal(0, items[0].GetProperty("paidInstallments").GetInt32());
		Assert.Equal((int)EEnrollmentStatus.Active, items[0].GetProperty("status").GetInt32());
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
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim("role", role)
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
}