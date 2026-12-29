using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Features.AcademyUnits;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Features.Members;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class SqlServerAcademyUnitConcurrencyTests
{
	private static string GetConnectionString() =>
		Environment.GetEnvironmentVariable("TRAININAPP_SQLSERVER_TEST_CONNECTION")
		?? "Server=(localdb)\\mssqllocaldb;Database=TraininApp_UnitConcurrencyTests;Trusted_Connection=True;TrustServerCertificate=True;";

	private static async Task<bool> IsSqlServerAvailableAsync(string connectionString)
	{
		try
		{
			var builder = new SqlConnectionStringBuilder(connectionString)
			{
				InitialCatalog = "master",
				ConnectTimeout = 2
			};
			await using var conn = new SqlConnection(builder.ConnectionString);
			await conn.OpenAsync();
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static async Task InitializeDatabaseAsync(DbContextOptions<AcademyDbContext> options)
	{
		await using var setupDb = new AcademyDbContext(options);
		await setupDb.Database.EnsureDeletedAsync();
		await setupDb.Database.EnsureCreatedAsync();

		await setupDb.Database.ExecuteSqlInterpolatedAsync(
			$"INSERT INTO AcademyUnits (Id, Code, Name, TaxId, TimeZoneId, Active, CreatedAt) VALUES ({AcademyUnit.DefaultHeadquartersId}, {"HQ"}, {"Matriz"}, {"00000000000191"}, {"America/Sao_Paulo"}, {true}, {DateTime.UtcNow})");
	}

	private static ApplicationUser CreateUser(Guid userId) => new()
	{
		Id = userId,
		UserName = $"sql-unit-{userId:N}@traininapp.local",
		NormalizedUserName = $"SQL-UNIT-{userId:N}@TRAININAPP.LOCAL",
		Email = $"sql-unit-{userId:N}@traininapp.local",
		NormalizedEmail = $"SQL-UNIT-{userId:N}@TRAININAPP.LOCAL",
		SecurityStamp = Guid.NewGuid().ToString()
	};

	[Fact]
	public async Task SqlServer_ConcurrentTransferAndTargetDeactivation_SerializesAndMaintainsInvariant()
	{
		var connectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(connectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = new DbContextOptionsBuilder<AcademyDbContext>().UseSqlServer(connectionString).Options;
		await InitializeDatabaseAsync(options);

		Guid memberId;
		Guid targetUnitId;

		await using (var seedDb = new AcademyDbContext(options))
		{
			var targetUnit = new AcademyUnit("UNIT-B", "Filial Sul", "11222333000181");
			var userId = Guid.CreateVersion7();
			seedDb.Users.Add(CreateUser(userId));
			seedDb.AcademyUnits.Add(targetUnit);

			var member = new Member(userId, "Aluno Concorrência", "12345678901", new DateOnly(1995, 5, 10), homeUnitId: AcademyUnit.DefaultHeadquartersId);
			seedDb.Members.Add(member);

			await seedDb.SaveChangesAsync();
			memberId = member.Id;
			targetUnitId = targetUnit.Id;
		}

		var transferTask = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(options);
			var handler = new ChangeMemberHomeUnitHandler(
				new MemberRepository(db),
				new AcademyUnitRepository(db),
				new EnrollmentRepository(db),
				new MemberTransferDomainService(),
				new TimelineService(db, TimeProvider.System),
				new UnitOfWork(db),
				new AcademyUnitConcurrencyService(db),
				TimeProvider.System);

			return await handler.Handle(new ChangeMemberHomeUnitCommand(memberId, targetUnitId), CancellationToken.None);
		});

		var deactivateTask = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(options);
			var handler = new DeactivateAcademyUnitHandler(
				new AcademyUnitRepository(db),
				new TimelineService(db, TimeProvider.System),
				new UnitOfWork(db),
				new AcademyUnitConcurrencyService(db),
				TimeProvider.System);

			return await handler.Handle(new DeactivateAcademyUnitCommand(targetUnitId), CancellationToken.None);
		});

		await Task.WhenAll(transferTask, deactivateTask);

		var transferResult = await transferTask;
		var deactivateResult = await deactivateTask;

		Assert.True(transferResult.IsSuccess ^ deactivateResult.IsSuccess);

		await using var verifyDb = new AcademyDbContext(options);
		var persistedMember = await verifyDb.Members.IgnoreQueryFilters().SingleAsync(m => m.Id == memberId);
		var persistedTarget = await verifyDb.AcademyUnits.IgnoreQueryFilters().SingleAsync(u => u.Id == targetUnitId);

		Assert.False(persistedMember.HomeUnitId == targetUnitId && !persistedTarget.Active);
		await verifyDb.Database.EnsureDeletedAsync();
	}

	[Fact]
	public async Task SqlServer_ConcurrentEnrollmentCreationAndUnitDeactivation_SerializesAndMaintainsInvariant()
	{
		var connectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(connectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = new DbContextOptionsBuilder<AcademyDbContext>().UseSqlServer(connectionString).Options;
		await InitializeDatabaseAsync(options);

		Guid memberId;
		Guid planId;
		Guid branchUnitId;

		await using (var seedDb = new AcademyDbContext(options))
		{
			var branchUnit = new AcademyUnit("UNIT-C", "Filial Oeste", "22333444000192");
			var userId = Guid.CreateVersion7();
			seedDb.Users.Add(CreateUser(userId));
			seedDb.AcademyUnits.Add(branchUnit);

			var member = new Member(userId, "Aluno Matrícula", "98765432100", new DateOnly(1992, 8, 20), homeUnitId: AcademyUnit.DefaultHeadquartersId);
			member.SignParQ(DateTime.UtcNow);
			var plan = new Plan("Plano Mensal", 200m, 0m, 1, 5);

			seedDb.Members.Add(member);
			seedDb.Plans.Add(plan);
			await seedDb.SaveChangesAsync();

			memberId = member.Id;
			planId = plan.Id;
			branchUnitId = branchUnit.Id;
		}

		var enrollTask = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(options);
			var handler = new CreateEnrollmentHandler(
				new MemberRepository(db),
				new PlanRepository(db),
				new AcademyUnitRepository(db),
				new EnrollmentRepository(db),
				new TimelineService(db, TimeProvider.System),
				new UnitOfWork(db),
				new EnrollmentDomainService(),
				new AcademyUnitConcurrencyService(db),
				TimeProvider.System);

			return await handler.Handle(
				new CreateEnrollmentCommand(memberId, planId, branchUnitId, DateOnly.FromDateTime(DateTime.UtcNow)),
				CancellationToken.None);
		});

		var deactivateTask = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(options);
			var handler = new DeactivateAcademyUnitHandler(
				new AcademyUnitRepository(db),
				new TimelineService(db, TimeProvider.System),
				new UnitOfWork(db),
				new AcademyUnitConcurrencyService(db),
				TimeProvider.System);

			return await handler.Handle(new DeactivateAcademyUnitCommand(branchUnitId), CancellationToken.None);
		});

		await Task.WhenAll(enrollTask, deactivateTask);

		var enrollResult = await enrollTask;
		var deactivateResult = await deactivateTask;

		Assert.True(enrollResult.IsSuccess ^ deactivateResult.IsSuccess);

		await using var verifyDb = new AcademyDbContext(options);
		var hasActiveEnrollment = await verifyDb.Enrollments.AnyAsync(e => e.HomeUnitId == branchUnitId && e.Status == EEnrollmentStatus.Active);
		var persistedUnit = await verifyDb.AcademyUnits.IgnoreQueryFilters().SingleAsync(u => u.Id == branchUnitId);

		Assert.False(hasActiveEnrollment && !persistedUnit.Active);
		await verifyDb.Database.EnsureDeletedAsync();
	}

	[Fact]
	public async Task SqlServer_OppositeCrossTransfers_DoNotDeadlockDueToDeterministicLockOrdering()
	{
		var connectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(connectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = new DbContextOptionsBuilder<AcademyDbContext>().UseSqlServer(connectionString).Options;
		await InitializeDatabaseAsync(options);

		Guid unitAId;
		Guid unitBId;
		Guid member1Id;
		Guid member2Id;

		await using (var seedDb = new AcademyDbContext(options))
		{
			var unitA = new AcademyUnit("UNIT-A", "Unidade A", "33444555000103");
			var unitB = new AcademyUnit("UNIT-B", "Unidade B", "44555666000114");
			var user1 = Guid.CreateVersion7();
			var user2 = Guid.CreateVersion7();
			seedDb.Users.AddRange(CreateUser(user1), CreateUser(user2));
			seedDb.AcademyUnits.AddRange(unitA, unitB);

			var member1 = new Member(user1, "Aluno 1", "11122233344", new DateOnly(1990, 1, 1), homeUnitId: unitA.Id);
			var member2 = new Member(user2, "Aluno 2", "55566677788", new DateOnly(1991, 2, 2), homeUnitId: unitB.Id);
			seedDb.Members.AddRange(member1, member2);

			await seedDb.SaveChangesAsync();
			unitAId = unitA.Id;
			unitBId = unitB.Id;
			member1Id = member1.Id;
			member2Id = member2.Id;
		}

		var transfer1 = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(options);
			var handler = new ChangeMemberHomeUnitHandler(
				new MemberRepository(db),
				new AcademyUnitRepository(db),
				new EnrollmentRepository(db),
				new MemberTransferDomainService(),
				new TimelineService(db, TimeProvider.System),
				new UnitOfWork(db),
				new AcademyUnitConcurrencyService(db),
				TimeProvider.System);

			return await handler.Handle(new ChangeMemberHomeUnitCommand(member1Id, unitBId), CancellationToken.None);
		});

		var transfer2 = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(options);
			var handler = new ChangeMemberHomeUnitHandler(
				new MemberRepository(db),
				new AcademyUnitRepository(db),
				new EnrollmentRepository(db),
				new MemberTransferDomainService(),
				new TimelineService(db, TimeProvider.System),
				new UnitOfWork(db),
				new AcademyUnitConcurrencyService(db),
				TimeProvider.System);

			return await handler.Handle(new ChangeMemberHomeUnitCommand(member2Id, unitAId), CancellationToken.None);
		});

		var results = await Task.WhenAll(transfer1, transfer2);

		Assert.All(results, r => Assert.True(r.IsSuccess));

		await using var verifyDb = new AcademyDbContext(options);
		Assert.Equal(unitBId, (await verifyDb.Members.SingleAsync(m => m.Id == member1Id)).HomeUnitId);
		Assert.Equal(unitAId, (await verifyDb.Members.SingleAsync(m => m.Id == member2Id)).HomeUnitId);
		await verifyDb.Database.EnsureDeletedAsync();
	}
}