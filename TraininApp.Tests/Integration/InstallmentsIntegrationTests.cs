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

public sealed class InstallmentsIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task SettleInstallment_WithPixAndIdempotencyKey_PersistsPaymentTimelineAndOutboxAtomically()
	{
		var seeded = await SeedEnrollmentAsync();
		var firstInstallment = seeded.Installments.OrderBy(i => i.InstallmentNumber).First();
		var idempotencyKey = $"settle-{Guid.NewGuid():N}";

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		memberClient.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);

		var payload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Pix });
		using var response = await memberClient.PostAsync($"/api/v1/installments/{firstInstallment.Id}/settle", Json(payload));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var root = doc.RootElement;
		Assert.Equal(firstInstallment.Id, root.GetProperty("id").GetGuid());
		Assert.Equal((int)EInstallmentStatus.Paid, root.GetProperty("status").GetInt32());
		Assert.Equal((int)EPaymentMethod.Pix, root.GetProperty("paymentMethod").GetInt32());
		Assert.Equal(JsonValueKind.String, root.GetProperty("paymentDate").ValueKind);

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();

		var persisted = await db.Installments.AsNoTracking().SingleAsync(i => i.Id == firstInstallment.Id);
		Assert.Equal(EInstallmentStatus.Paid, persisted.Status);
		Assert.Equal(EPaymentMethod.Pix, persisted.PaymentMethod);

		var timelineCount = await db.TimelineEntries
			.CountAsync(t => t.MemberId == seeded.MemberId
				&& t.RelatedEntityId == firstInstallment.Id
				&& t.RelatedEntityType == "Installment"
				&& t.EventType == "InstallmentPaid");
		Assert.Equal(1, timelineCount);

		var outboxCount = await db.PaymentOutboxMessages
			.CountAsync(o => o.InstallmentId == firstInstallment.Id && o.MemberId == seeded.MemberId);
		Assert.Equal(1, outboxCount);
	}

	[Fact]
	public async Task SettleInstallment_DuplicateRequestWithSameKeyAndSamePayload_Returns200WithoutDuplicatingSideEffects()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();
		var idempotencyKey = $"replay-{Guid.NewGuid():N}";
		var payload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.CreditCard });

		using var adminClient1 = CreateClientForRole("Admin");
		adminClient1.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);
		using var firstResponse = await adminClient1.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(payload));
		Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
		var firstBody = await firstResponse.Content.ReadAsStringAsync();

		using var adminClient2 = CreateClientForRole("Admin");
		adminClient2.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);
		using var replayResponse = await adminClient2.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(payload));
		Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
		var replayBody = await replayResponse.Content.ReadAsStringAsync();

		Assert.Equal(firstBody, replayBody);

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		Assert.Equal(1, await db.PaymentOutboxMessages.CountAsync(o => o.InstallmentId == installment.Id));
		Assert.Equal(1, await db.TimelineEntries.CountAsync(t => t.RelatedEntityId == installment.Id && t.EventType == "InstallmentPaid"));
	}

	[Fact]
	public async Task SettleInstallment_SameIdempotencyKeyWithDifferentPayload_ReturnsConflict()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();
		var idempotencyKey = $"conflict-{Guid.NewGuid():N}";

		using var adminClient1 = CreateClientForRole("Admin");
		adminClient1.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);
		var pixPayload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Pix });
		using var firstResponse = await adminClient1.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(pixPayload));
		Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

		using var adminClient2 = CreateClientForRole("Admin");
		adminClient2.DefaultRequestHeaders.Add("Idempotency-Key", idempotencyKey);
		var cashPayload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Cash });
		using var secondResponse = await adminClient2.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(cashPayload));
		Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
	}

	[Fact]
	public async Task SettleInstallment_AlreadyPaidWithNewKey_ReturnsConflict()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();
		var payload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Pix });

		using var adminClient1 = CreateClientForRole("Admin");
		adminClient1.DefaultRequestHeaders.Add("Idempotency-Key", $"paid-1-{Guid.NewGuid():N}");
		using var firstResponse = await adminClient1.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(payload));
		Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

		using var adminClient2 = CreateClientForRole("Admin");
		adminClient2.DefaultRequestHeaders.Add("Idempotency-Key", $"paid-2-{Guid.NewGuid():N}");
		using var secondResponse = await adminClient2.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(payload));
		Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
	}

	[Fact]
	public async Task SettleInstallment_MemberTryingToPayWithCash_ReturnsBadRequest()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		memberClient.DefaultRequestHeaders.Add("Idempotency-Key", $"cash-{Guid.NewGuid():N}");

		var payload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Cash });
		using var response = await memberClient.PostAsync($"/api/v1/installments/{installment.Id}/settle", Json(payload));

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task SettleInstallment_MemberPayingAnotherMembersInstallment_ReturnsForbidden()
	{
		var victimSeed = await SeedEnrollmentAsync();
		var attackerSeed = await SeedEnrollmentAsync();
		var victimInstallment = victimSeed.Installments.First();

		using var attackerClient = CreateClientForRole("Member", attackerSeed.MemberUserId);
		attackerClient.DefaultRequestHeaders.Add("Idempotency-Key", $"idor-{Guid.NewGuid():N}");

		var payload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Pix });
		using var response = await attackerClient.PostAsync($"/api/v1/installments/{victimInstallment.Id}/settle", Json(payload));

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task SettleInstallment_CancellationFeeOnCanceledEnrollment_SucceedsWithOk()
	{
		var seeded = await SeedEnrollmentAsync(canceledWithFee: true);
		var feeInstallment = seeded.Installments.Single(i => i.IsCancellationFee);

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		memberClient.DefaultRequestHeaders.Add("Idempotency-Key", $"fee-{Guid.NewGuid():N}");

		var payload = JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.DebitCard });
		using var response = await memberClient.PostAsync($"/api/v1/installments/{feeInstallment.Id}/settle", Json(payload));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.True(doc.RootElement.GetProperty("isCancellationFee").GetBoolean());
		Assert.Equal((int)EInstallmentStatus.Paid, doc.RootElement.GetProperty("status").GetInt32());
	}

	[Fact]
	public async Task ListAndGetById_EnforcesAntiIdorForMemberAndAllowsFilteringForAdmin()
	{
		var seedA = await SeedEnrollmentAsync();
		var seedB = await SeedEnrollmentAsync();

		using var memberAClient = CreateClientForRole("Member", seedA.MemberUserId);

		using var listResponse = await memberAClient.GetAsync("/api/v1/installments?page=1&pageSize=20");
		Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

		using var listDoc = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
		var items = listDoc.RootElement.GetProperty("items").EnumerateArray().ToList();
		Assert.Equal(2, items.Count);
		Assert.All(items, item => Assert.Equal(seedA.MemberId, item.GetProperty("memberId").GetGuid()));

		using var forbiddenGet = await memberAClient.GetAsync($"/api/v1/installments/{seedB.Installments.First().Id}");
		Assert.Equal(HttpStatusCode.Forbidden, forbiddenGet.StatusCode);

		using var adminClient = CreateClientForRole("Admin");
		using var adminList = await adminClient.GetAsync($"/api/v1/installments?memberId={seedB.MemberId}&status=0");
		Assert.Equal(HttpStatusCode.OK, adminList.StatusCode);

		using var adminDoc = JsonDocument.Parse(await adminList.Content.ReadAsStringAsync());
		Assert.Equal(2, adminDoc.RootElement.GetProperty("totalItems").GetInt32());
	}

	private async Task<SeededEnrollment> SeedEnrollmentAsync(bool canceledWithFee = false)
	{
		var memberUserId = Guid.CreateVersion7();
		var member = new Member(memberUserId, $"Aluno Parcela {Guid.NewGuid():N}", $"INS-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 6, 15));
		member.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano Parcela {Guid.NewGuid():N}", monthlyBaseAmount: 180m, enrollmentFee: 20m, durationMonths: 2, daysPerWeek: 5);
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(
			member.Id,
			plan.Id,
			AcademyUnit.DefaultHeadquartersId,
			startDate,
			startDate.AddMonths(2),
			plan.MonthlyBaseAmount);

		var inst1 = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, startDate, 200m);
		var inst2 = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 2, startDate.AddMonths(1), 180m);
		enrollment.Installments.Add(inst1);
		enrollment.Installments.Add(inst2);

		if (canceledWithFee)
		{
			inst1.Cancel();
			inst2.Cancel();
			var fee = Installment.CreateCancellationFee(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 3, startDate, 60m);
			enrollment.Installments.Add(fee);
			enrollment.Cancel();
		}

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Members.Add(member);
		db.Plans.Add(plan);
		db.Enrollments.Add(enrollment);
		await db.SaveChangesAsync();

		return new SeededEnrollment(memberUserId, member.Id, enrollment.Id, enrollment.Installments.ToList());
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

	private sealed record SeededEnrollment(
		Guid MemberUserId,
		Guid MemberId,
		Guid EnrollmentId,
		IReadOnlyList<Installment> Installments);
}