using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using TraininApp.API.Contracts.Members;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class MemberHomeUnitEndpointsTests : IAsyncLifetime
{
	private readonly string _connectionString;
	private readonly SqliteConnection _keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory _factory;

	public MemberHomeUnitEndpointsTests()
	{
		_connectionString = $"Data Source=file:memberunit_{Guid.NewGuid():N}?mode=memory&cache=shared";
		_keeperConnection = new SqliteConnection(_connectionString);
		_keeperConnection.Open();
		_factory = new UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory(_connectionString);
	}

	public async Task InitializeAsync()
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		await db.Database.EnsureCreatedAsync();
	}

	public async Task DisposeAsync()
	{
		await _factory.DisposeAsync();
		await _keeperConnection.DisposeAsync();
	}

	[Fact]
	public async Task PatchHomeUnit_ValidTransfer_Returns200UpdatesMemberAndEnrollmentPreservesInstallmentsAndLogsTimeline()
	{
		var seed = await SeedMemberWithEnrollmentAsync();
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var payload = await response.Content.ReadFromJsonAsync<ChangeMemberHomeUnitResponse>();
		Assert.NotNull(payload);
		Assert.Equal(seed.MemberId, payload.MemberId);
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, payload.PreviousHomeUnitId);
		Assert.Equal(seed.TargetUnitId, payload.CurrentHomeUnitId);
		Assert.True(payload.EnrollmentUpdated);
		Assert.True(payload.Changed);

		await using var verifyScope = _factory.Services.CreateAsyncScope();
		var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var member = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
		var enrollment = await db.Enrollments.Include(e => e.Installments).SingleAsync(e => e.Id == seed.EnrollmentId);
		var paidInstallment = enrollment.Installments.Single(i => i.InstallmentNumber == 1);

		Assert.Equal(seed.TargetUnitId, member.HomeUnitId);
		Assert.Equal(seed.TargetUnitId, enrollment.HomeUnitId);
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, paidInstallment.UnitId);
		Assert.Equal(EInstallmentStatus.Paid, paidInstallment.Status);
		Assert.True(await db.TimelineEntries.AnyAsync(t => t.MemberId == seed.MemberId && t.EventType == "MemberHomeUnitTransferred"));
	}

	[Fact]
	public async Task PatchHomeUnit_TargetUnitNotFound_Returns404NotFound()
	{
		var seed = await SeedMemberWithEnrollmentAsync(withEnrollment: false);
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(Guid.CreateVersion7()));

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task PatchHomeUnit_TargetUnitInactive_Returns409Conflict()
	{
		var seed = await SeedMemberWithEnrollmentAsync(withEnrollment: false, targetUnitActive: false);
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task PatchHomeUnit_SameUnitAsCurrent_Returns200IdempotentWithoutDuplicatingTimeline()
	{
		var seed = await SeedMemberWithEnrollmentAsync(withEnrollment: false);
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(AcademyUnit.DefaultHeadquartersId));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var payload = await response.Content.ReadFromJsonAsync<ChangeMemberHomeUnitResponse>();
		Assert.NotNull(payload);
		Assert.False(payload.Changed);

		await using var verifyScope = _factory.Services.CreateAsyncScope();
		var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		Assert.Equal(0, await db.TimelineEntries.CountAsync(t => t.MemberId == seed.MemberId && t.EventType == "MemberHomeUnitTransferred"));
	}
	[Fact]
	public async Task PatchHomeUnit_MemberNotFound_Returns404NotFound()
	{
		var seed = await SeedMemberWithEnrollmentAsync(withEnrollment: false);
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{Guid.CreateVersion7()}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task PatchHomeUnit_FrozenEnrollment_Returns409Conflict()
	{
		var seed = await SeedMemberWithEnrollmentAsync(freezeEnrollment: true);
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task PatchHomeUnit_OverdueInstallment_Returns409Conflict()
	{
		var seed = await SeedMemberWithEnrollmentAsync(overdueInstallment: true);
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task PatchHomeUnit_AsMemberRole_Returns403Forbidden()
	{
		var seed = await SeedMemberWithEnrollmentAsync(withEnrollment: false);
		using var memberClient = CreateClientForRole(AppRoles.Member, seed.MemberUserId);

		var response = await memberClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task PatchHomeUnit_WhenTimelineServiceFails_RollsBackMemberAndEnrollmentChanges()
	{
		var seed = await SeedMemberWithEnrollmentAsync();

		await using var failingFactory = _factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureServices(services =>
			{
				services.RemoveAll<ITimelineService>();
				services.AddScoped<ITimelineService, FailingTransferTimelineService>();
			});
		});

		using var adminClient = CreateClientForRole(AppRoles.Admin, factory: failingFactory);

		var response = await adminClient.PatchAsJsonAsync(
			$"/api/v1/members/{seed.MemberId}/home-unit",
			new ChangeMemberHomeUnitRequest(seed.TargetUnitId));

		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

		await using var verifyScope = _factory.Services.CreateAsyncScope();
		var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var member = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
		var enrollment = await db.Enrollments.SingleAsync(e => e.Id == seed.EnrollmentId);

		Assert.Equal(AcademyUnit.DefaultHeadquartersId, member.HomeUnitId);
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, enrollment.HomeUnitId);
	}
	private async Task<(Guid MemberId, Guid MemberUserId, Guid TargetUnitId, Guid EnrollmentId)> SeedMemberWithEnrollmentAsync(
		bool withEnrollment = true,
		bool targetUnitActive = true,
		bool freezeEnrollment = false,
		bool overdueInstallment = false)
	{
		await using var scope = _factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();

		var targetUnit = new AcademyUnit($"UNIT-{Guid.NewGuid():N}"[..12], "Filial Destino", $"{Random.Shared.Next(10000000, 99999999)}000199");
		if (!targetUnitActive)
			targetUnit.Deactivate(DateTime.UtcNow);
		db.AcademyUnits.Add(targetUnit);

		var userId = Guid.CreateVersion7();
		db.Users.Add(new ApplicationUser
		{
			Id = userId,
			UserName = $"member-{userId:N}@traininapp.local",
			NormalizedUserName = $"MEMBER-{userId:N}@TRAININAPP.LOCAL",
			Email = $"member-{userId:N}@traininapp.local",
			NormalizedEmail = $"MEMBER-{userId:N}@TRAININAPP.LOCAL",
			SecurityStamp = Guid.NewGuid().ToString()
		});

		var member = new Member(userId, "Aluno Teste HTTP", $"{Random.Shared.Next(100000000, 999999999)}01", new DateOnly(1995, 4, 10));
		db.Members.Add(member);

		Guid enrollmentId = Guid.Empty;
		if (withEnrollment)
		{
			var plan = new Plan($"Plano-{Guid.NewGuid():N}"[..15], 250m, 0m, 2, 5);
			db.Plans.Add(plan);

			var today = DateOnly.FromDateTime(DateTime.UtcNow);
			var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, today.AddDays(-15), today.AddDays(45), 250m);
			var inst1 = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, today.AddDays(-15), 250m);
			if (overdueInstallment)
				inst1.MarkAsOverdue(today, DateTime.UtcNow);
			else
				inst1.Settle(EPaymentMethod.Pix, DateTime.UtcNow.AddDays(-15));

			enrollment.Installments.Add(inst1);

			if (freezeEnrollment)
				enrollment.Freeze(today.AddDays(-1));

			db.Enrollments.Add(enrollment);
			enrollmentId = enrollment.Id;
		}

		await db.SaveChangesAsync();
		return (member.Id, userId, targetUnit.Id, enrollmentId);
	}

	private HttpClient CreateClientForRole(string role, Guid? userId = null, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>? factory = null)
	{
		var client = (factory ?? _factory).CreateClient();
		var sub = (userId ?? Guid.CreateVersion7()).ToString();
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, sub),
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

		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
		return client;
	}


	private sealed class FailingTransferTimelineService : ITimelineService
	{
		public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken)
			=> throw new InvalidOperationException("Falha simulada na timeline.");

		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
		public Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
		public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
	}
}