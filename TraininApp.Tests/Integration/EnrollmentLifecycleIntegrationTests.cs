using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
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

public sealed class EnrollmentLifecycleIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task SwitchPlan_ClosesPreviousEnrollment_PreservesPaidInstallments_AndCreatesNewEnrollment()
	{
		var member = new Member(Guid.CreateVersion7(), "Aluno Troca Plano", $"SWP-{Guid.NewGuid():N}"[..14], new DateOnly(1995, 5, 10));
		member.SignParQ(DateTime.UtcNow);

		var currentPlan = new Plan($"Plano Mensal {Guid.NewGuid():N}", 200m, 50m, 3, 5);
		var targetPlan = new Plan($"Plano Anual {Guid.NewGuid():N}", 150m, 80m, 12, 7, EPlanAccessScope.Network, 6, 15m);

		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(member.Id, currentPlan.Id, AcademyUnit.DefaultHeadquartersId, today, today.AddMonths(3), currentPlan.MonthlyBaseAmount);

		var firstInstallment = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, today, 250m);
		firstInstallment.Settle(EPaymentMethod.Pix);
		enrollment.Installments.Add(firstInstallment);
		enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 2, today.AddMonths(1), 200m));
		enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 3, today.AddMonths(2), 200m));

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.AddRange(currentPlan, targetPlan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		using var client = CreateClientForRole("Admin");
		var payload = JsonSerializer.Serialize(new { newPlanId = targetPlan.Id, waiveEnrollmentFee = true });
		using var response = await client.PostAsync($"/api/v1/enrollments/{enrollment.Id}/switch-plan", Json(payload));

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);

		using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var newEnrollmentId = json.RootElement.GetProperty("id").GetGuid();
		Assert.NotEqual(enrollment.Id, newEnrollmentId);
		Assert.Equal((int)EEnrollmentStatus.Active, json.RootElement.GetProperty("status").GetInt32());
		Assert.Equal(12, json.RootElement.GetProperty("installments").GetArrayLength());
		Assert.Equal(150m, json.RootElement.GetProperty("installments")[0].GetProperty("amount").GetDecimal());

		using (var verifyScope = factory.Services.CreateScope())
		{
			var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var oldEnrollment = await db.Enrollments.Include(e => e.Installments).SingleAsync(e => e.Id == enrollment.Id);
			Assert.Equal(EEnrollmentStatus.Closed, oldEnrollment.Status);
			Assert.Single(oldEnrollment.Installments, i => i.Status == EInstallmentStatus.Paid);
			Assert.Equal(2, oldEnrollment.Installments.Count(i => i.Status == EInstallmentStatus.Canceled));

			var hasUpdatedEvent = await db.TimelineEntries.AnyAsync(t =>
				t.MemberId == member.Id &&
				t.RelatedEntityId == enrollment.Id &&
				t.RelatedEntityType == "Enrollment" &&
				t.EventType == "EnrollmentUpdated");

			var hasCreatedEvent = await db.TimelineEntries.AnyAsync(t =>
				t.MemberId == member.Id &&
				t.RelatedEntityId == newEnrollmentId &&
				t.RelatedEntityType == "Enrollment" &&
				t.EventType == "EnrollmentCreated");

			Assert.True(hasUpdatedEvent);
			Assert.True(hasCreatedEvent);
		}
	}

	[Fact]
	public async Task SwitchPlan_ToSamePlan_ReturnsConflict()
	{
		var member = new Member(Guid.CreateVersion7(), "Aluno Mesmo Plano", $"SMP-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 4, 10));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Unico {Guid.NewGuid():N}", 180m, 0m, 3, 5);
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, today, today.AddMonths(3), 180m);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		using var client = CreateClientForRole("Admin");
		var payload = JsonSerializer.Serialize(new { newPlanId = plan.Id });
		using var response = await client.PostAsync($"/api/v1/enrollments/{enrollment.Id}/switch-plan", Json(payload));

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task FreezeAndUnfreeze_PostponesFuturePendingInstallmentsAndEndDate_PreservingOverdueInstallments()
	{
		var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero));
		using var customFactory = factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureTestServices(services =>
			{
				services.AddSingleton<TimeProvider>(fakeTime);
			});
		});

		var member = new Member(Guid.CreateVersion7(), "Aluno Trancamento", $"FRZ-{Guid.NewGuid():N}"[..14], new DateOnly(1992, 8, 20));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Freeze {Guid.NewGuid():N}", 200m, 0m, 3, 5);

		var overdueDate = new DateOnly(2026, 12, 10);
		var futureDueDate = new DateOnly(2027, 1, 15);
		var initialEndDate = new DateOnly(2027, 3, 15);
		var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, overdueDate, initialEndDate, 200m);

		enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, overdueDate, 200m));
		enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 2, futureDueDate, 200m));

		using (var scope = customFactory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		using var client = CreateClientForFactory(customFactory, "Admin");

		using var freezeResponse = await client.PatchAsync($"/api/v1/enrollments/{enrollment.Id}/freeze", null);
		Assert.Equal(HttpStatusCode.OK, freezeResponse.StatusCode);

		using var duplicateFreezeResponse = await client.PatchAsync($"/api/v1/enrollments/{enrollment.Id}/freeze", null);
		Assert.Equal(HttpStatusCode.Conflict, duplicateFreezeResponse.StatusCode);

		fakeTime.Advance(TimeSpan.FromDays(10));

		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("Admin"));

		using var unfreezeResponse = await client.PatchAsync($"/api/v1/enrollments/{enrollment.Id}/unfreeze", null);
		Assert.Equal(HttpStatusCode.OK, unfreezeResponse.StatusCode);

		using (var verifyScope = customFactory.Services.CreateScope())
		{
			var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var updated = await db.Enrollments.Include(e => e.Installments).SingleAsync(e => e.Id == enrollment.Id);

			Assert.Equal(EEnrollmentStatus.Active, updated.Status);
			Assert.Null(updated.FrozenAt);
			Assert.Equal(initialEndDate.AddDays(10), updated.EndDate);

			var overdueInstallment = updated.Installments.Single(i => i.InstallmentNumber == 1);
			var futureInstallment = updated.Installments.Single(i => i.InstallmentNumber == 2);

			Assert.Equal(overdueDate, overdueInstallment.DueDate);
			Assert.Equal(futureDueDate.AddDays(10), futureInstallment.DueDate);
		}
	}

	[Fact]
	public async Task Cancel_WithinLockInPeriod_CancelsPendingAndGeneratesCancellationFeeInstallment()
	{
		var member = new Member(Guid.CreateVersion7(), "Aluno Multa", $"MLT-{Guid.NewGuid():N}"[..14], new DateOnly(1990, 2, 15));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Fidelidade {Guid.NewGuid():N}", 200m, 0m, 6, 5, EPlanAccessScope.SingleUnit, lockInMonths: 6, cancellationFeePercentage: 20m);
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, today, today.AddMonths(6), 200m);

		var paid = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, today, 200m);
		paid.Settle(EPaymentMethod.CreditCard);
		enrollment.Installments.Add(paid);

		for (var n = 2; n <= 6; n++)
		{
			enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, n, today.AddMonths(n - 1), 200m));
		}

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		using var client = CreateClientForRole("Admin");
		var payload = JsonSerializer.Serialize(new { reason = "Mudança de cidade" });
		using var response = await client.PostAsync($"/api/v1/enrollments/{enrollment.Id}/cancel", Json(payload));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var apiFeeInstallment = doc.RootElement
			.GetProperty("installments")
			.EnumerateArray()
			.Single(i => i.GetProperty("status").GetInt32() == (int)EInstallmentStatus.Pending);

		Assert.True(apiFeeInstallment.GetProperty("isCancellationFee").GetBoolean());
		Assert.Equal(200m, apiFeeInstallment.GetProperty("amount").GetDecimal());

		using (var verifyScope = factory.Services.CreateScope())
		{
			var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var canceled = await db.Enrollments.Include(e => e.Installments).SingleAsync(e => e.Id == enrollment.Id);

			Assert.Equal(EEnrollmentStatus.Canceled, canceled.Status);
			Assert.Single(canceled.Installments, i => i.Status == EInstallmentStatus.Paid);
			Assert.Equal(5, canceled.Installments.Count(i => i.Status == EInstallmentStatus.Canceled));

			var feeInstallment = Assert.Single(canceled.Installments, i => i.Status == EInstallmentStatus.Pending);
			Assert.Equal(7, feeInstallment.InstallmentNumber);
			Assert.Equal(200m, feeInstallment.Amount);
			Assert.True(feeInstallment.IsCancellationFee);

			var hasCancelledEvent = await db.TimelineEntries.AnyAsync(t =>
				t.MemberId == member.Id &&
				t.RelatedEntityId == enrollment.Id &&
				t.RelatedEntityType == "Enrollment" &&
				t.EventType == "EnrollmentCancelled");
			Assert.True(hasCancelledEvent);
		}
	}

	[Fact]
	public async Task Cancel_FrozenEnrollmentWithoutLockIn_CancelsEnrollmentWithoutGeneratingFee()
	{
		var member = new Member(Guid.CreateVersion7(), "Aluno Sem Multa", $"SMU-{Guid.NewGuid():N}"[..14], new DateOnly(1993, 7, 7));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Sem Multa {Guid.NewGuid():N}", 150m, 0m, 3, 5, EPlanAccessScope.SingleUnit, lockInMonths: 0, cancellationFeePercentage: 0m);
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, today, today.AddMonths(3), 150m);
		enrollment.Freeze(today);

		enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, today, 150m));
		enrollment.Installments.Add(new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 2, today.AddMonths(1), 150m));

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		using var client = CreateClientForRole("Admin");
		using var response = await client.PostAsync($"/api/v1/enrollments/{enrollment.Id}/cancel", null);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using (var verifyScope = factory.Services.CreateScope())
		{
			var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var canceled = await db.Enrollments.Include(e => e.Installments).SingleAsync(e => e.Id == enrollment.Id);

			Assert.Equal(EEnrollmentStatus.Canceled, canceled.Status);
			Assert.DoesNotContain(canceled.Installments, i => i.Status == EInstallmentStatus.Pending);
			Assert.Equal(2, canceled.Installments.Count(i => i.Status == EInstallmentStatus.Canceled));
		}
	}

	[Fact]
	public async Task MemberRole_CannotFreezeOtherMemberEnrollment_AndCanListOwnEnrollments()
	{
		var ownerUserId = Guid.CreateVersion7();
		var ownerMember = new Member(ownerUserId, "Aluno Dono", $"OWN-{Guid.NewGuid():N}"[..14], new DateOnly(1995, 1, 10));
		ownerMember.SignParQ(DateTime.UtcNow);

		var otherUserId = Guid.CreateVersion7();
		var plan = new Plan($"Plano IDOR {Guid.NewGuid():N}", 150m, 0m, 3, 5);
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(ownerMember.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, today, today.AddMonths(3), 150m);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(ownerMember);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		using var otherMemberClient = CreateClientForRole("Member", otherUserId);
		using var forbidResponse = await otherMemberClient.PatchAsync($"/api/v1/enrollments/{enrollment.Id}/freeze", null);
		Assert.Equal(HttpStatusCode.Forbidden, forbidResponse.StatusCode);

		using var ownerClient = CreateClientForRole("Member", ownerUserId);
		using var listResponse = await ownerClient.GetAsync("/api/v1/enrollments?page=1&pageSize=10");
		Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
	}

	private HttpClient CreateClientForRole(string role, Guid? userId = null)
		=> CreateClientForFactory(factory, role, userId);

	private static HttpClient CreateClientForFactory(WebApplicationFactory<Program> targetFactory, string role, Guid? userId = null)
	{
		var client = targetFactory.CreateClient();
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