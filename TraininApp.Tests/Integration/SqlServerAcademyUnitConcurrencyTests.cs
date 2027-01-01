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

	private static DbContextOptions<AcademyDbContext> CreateIsolatedOptions(string baseConnectionString)
	{
		var builder = new SqlConnectionStringBuilder(baseConnectionString)
		{
			InitialCatalog = $"TraininApp_Concurrency_{Guid.NewGuid():N}"
		};
		return new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlServer(builder.ConnectionString)
			.Options;
	}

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
		var baseConnectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(baseConnectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = CreateIsolatedOptions(baseConnectionString);
		await InitializeDatabaseAsync(options);

		try
		{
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
		}
		finally
		{
			await using var cleanupDb = new AcademyDbContext(options);
			await cleanupDb.Database.EnsureDeletedAsync();
		}
	}

	[Fact]
	public async Task SqlServer_ConcurrentEnrollmentCreationAndUnitDeactivation_SerializesAndMaintainsInvariant()
	{
		var baseConnectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(baseConnectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = CreateIsolatedOptions(baseConnectionString);
		await InitializeDatabaseAsync(options);

		try
		{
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
		}
		finally
		{
			await using var cleanupDb = new AcademyDbContext(options);
			await cleanupDb.Database.EnsureDeletedAsync();
		}
	}

	[Fact]
	public async Task SqlServer_OppositeCrossTransfers_DoNotDeadlockDueToDeterministicLockOrdering()
	{
		var baseConnectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(baseConnectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = CreateIsolatedOptions(baseConnectionString);
		await InitializeDatabaseAsync(options);

		try
		{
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
		}
		finally
		{
			await using var cleanupDb = new AcademyDbContext(options);
			await cleanupDb.Database.EnsureDeletedAsync();
		}
	}

	[Fact]
	public async Task SqlServer_ConcurrentSwitchPlanAndMemberTransfer_SerializesAndPreservesUnitInvariant()
	{
		var baseConnectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(baseConnectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = CreateIsolatedOptions(baseConnectionString);
		await InitializeDatabaseAsync(options);

		try
		{
			Guid unitAId;
			Guid unitBId;
			Guid memberId;
			Guid enrollmentId;
			Guid newPlanId;

			await using (var seedDb = new AcademyDbContext(options))
			{
				var unitA = new AcademyUnit("UNIT-SW1", "Unidade Origem Switch", "55666777000125");
				var unitB = new AcademyUnit("UNIT-SW2", "Unidade Destino Switch", "66777888000136");
				var userId = Guid.CreateVersion7();
				seedDb.Users.Add(CreateUser(userId));
				seedDb.AcademyUnits.AddRange(unitA, unitB);

				var member = new Member(userId, "Aluno Race Switch", "44455566677", new DateOnly(1992, 5, 12), homeUnitId: unitA.Id);
				member.SignParQ(DateTime.UtcNow);
				var currentPlan = new Plan("Plano Atual Race", 150m, 0m, 3, 5);
				var targetPlan = new Plan("Plano Novo Race", 220m, 30m, 6, 7);

				var today = DateOnly.FromDateTime(DateTime.UtcNow);
				var enrollment = new Enrollment(member.Id, currentPlan.Id, unitA.Id, today, today.AddMonths(3), 150m);
				enrollment.Installments.Add(new Installment(enrollment.Id, unitA.Id, 1, today, 150m));

				seedDb.Members.Add(member);
				seedDb.Plans.AddRange(currentPlan, targetPlan);
				seedDb.Enrollments.Add(enrollment);
				await seedDb.SaveChangesAsync();

				unitAId = unitA.Id;
				unitBId = unitB.Id;
				memberId = member.Id;
				enrollmentId = enrollment.Id;
				newPlanId = targetPlan.Id;
			}

			var readyBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var readyCount = 0;

			void SignalReady()
			{
				if (Interlocked.Increment(ref readyCount) == 2)
					readyBarrier.TrySetResult();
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

				SignalReady();
				await startGate.Task;

				return await handler.Handle(new ChangeMemberHomeUnitCommand(memberId, unitBId), CancellationToken.None);
			});

			var switchTask = Task.Run(async () =>
			{
				await using var db = new AcademyDbContext(options);
				var handler = new SwitchPlanHandler(
					new EnrollmentRepository(db),
					new MemberRepository(db),
					new PlanRepository(db),
					new AcademyUnitRepository(db),
					new TimelineService(db, TimeProvider.System),
					new UnitOfWork(db),
					new EnrollmentDomainService(),
					new AcademyUnitConcurrencyService(db),
					TimeProvider.System);

				SignalReady();
				await startGate.Task;

				return await handler.Handle(new SwitchPlanCommand(enrollmentId, newPlanId, DateOnly.FromDateTime(DateTime.UtcNow)), CancellationToken.None);
			});

			await readyBarrier.Task;
			startGate.TrySetResult();
			await Task.WhenAll(transferTask, switchTask);

			var transferResult = await transferTask;
			var switchResult = await switchTask;

			Assert.True(transferResult.IsSuccess, transferResult.Error?.Message);
			Assert.True(switchResult.IsSuccess, switchResult.Error?.Message);

			await using var verifyDb = new AcademyDbContext(options);
			var allEnrollments = await verifyDb.Enrollments
				.Include(e => e.Installments)
				.Where(e => e.MemberId == memberId)
				.ToListAsync();

			Assert.Equal(2, allEnrollments.Count);
			var activeEnrollment = Assert.Single(allEnrollments, e => e.Status == EEnrollmentStatus.Active);
			var closedEnrollment = Assert.Single(allEnrollments, e => e.Status == EEnrollmentStatus.Closed);
			var finalMember = await verifyDb.Members.SingleAsync(m => m.Id == memberId);

			// Invariantes finais de integridade relacional e financeira
			Assert.Equal(unitBId, finalMember.HomeUnitId);
			Assert.Equal(unitBId, activeEnrollment.HomeUnitId);
			Assert.Equal(6, activeEnrollment.Installments.Count);

			// Todas as parcelas da nova matrícula devem pertencer atomicamente à mesma unidade:
			// unitBId (se Transfer serializou antes) ou unitAId (se SwitchPlan serializou antes, preservando UnitId imutável)
			var installmentUnits = activeEnrollment.Installments.Select(i => i.UnitId).Distinct().ToList();
			var consistentInstallmentUnitId = Assert.Single(installmentUnits);
			Assert.Contains(consistentInstallmentUnitId, new[] { unitAId, unitBId });

			Assert.All(activeEnrollment.Installments, i =>
				Assert.Equal(activeEnrollment.Id, i.EnrollmentId));

			var closedInstallment = Assert.Single(closedEnrollment.Installments);
			Assert.Equal(EInstallmentStatus.Canceled, closedInstallment.Status);
			Assert.Equal(unitAId, closedInstallment.UnitId);
		}
		finally
		{
			await using var cleanupDb = new AcademyDbContext(options);
			await cleanupDb.Database.EnsureDeletedAsync();
		}
	}

	[Fact]
	public async Task SqlServer_ConcurrentCheckInsAtLastCapacitySlot_SerializesViaDatabaseLockAndAllowsOnlyOne()
	{
		var baseConnectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(baseConnectionString))
			Assert.Fail("SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = CreateIsolatedOptions(baseConnectionString);
		await InitializeDatabaseAsync(options);

		try
		{
			var checkInUtc = new DateTimeOffset(2026, 7, 15, 14, 0, 0, TimeSpan.Zero); // 11:00 BRT
			Guid unitId;
			Guid member1Id;
			Guid member2Id;

			await using (var seedDb = new AcademyDbContext(options))
			{
				var unit = new AcademyUnit(
					"UNIT-CAP",
					"Unidade Capacidade SQL",
					"77888999000147",
					AcademyUnit.DefaultTimeZoneId,
					openingTime: new TimeOnly(6, 0),
					closingTime: new TimeOnly(22, 0),
					maxSimultaneousCapacity: 1);

				var user1 = Guid.CreateVersion7();
				var user2 = Guid.CreateVersion7();
				seedDb.Users.AddRange(CreateUser(user1), CreateUser(user2));
				seedDb.AcademyUnits.Add(unit);

				var member1 = new Member(user1, "Aluno Cap 1", "11122233344", new DateOnly(1994, 4, 10), homeUnitId: unit.Id);
				var member2 = new Member(user2, "Aluno Cap 2", "55566677788", new DateOnly(1995, 5, 11), homeUnitId: unit.Id);
				member1.SignParQ(checkInUtc.UtcDateTime);
				member2.SignParQ(checkInUtc.UtcDateTime);

				var plan = new Plan("Plano Cap SQL", 180m, 0m, 1, 5);
				var todayLocal = unit.GetLocalDate(checkInUtc);
				var enr1 = new Enrollment(member1.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 180m);
				var enr2 = new Enrollment(member2.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 180m);

				seedDb.Members.AddRange(member1, member2);
				seedDb.Plans.Add(plan);
				seedDb.Enrollments.AddRange(enr1, enr2);
				await seedDb.SaveChangesAsync();

				unitId = unit.Id;
				member1Id = member1.Id;
				member2Id = member2.Id;
			}

			var readyBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var readyCount = 0;

			void SignalReady()
			{
				if (Interlocked.Increment(ref readyCount) == 2)
					readyBarrier.TrySetResult();
			}

			var fixedTime = new FixedUtcTimeProvider(checkInUtc);

			var task1 = Task.Run(async () =>
			{
				await using var db = new AcademyDbContext(options);
				var handler = new TraininApp.Application.Features.UnitCheckIns.RegisterUnitCheckInHandler(
					db,
					new UnitCheckInRepository(db),
					new TimelineService(db, fixedTime),
					new UnitOfWork(db),
					new AccessControlDomainService(),
					new AcademyUnitConcurrencyService(db),
					fixedTime);

				SignalReady();
				await startGate.Task;
				return await handler.Handle(new TraininApp.Application.Features.UnitCheckIns.RegisterUnitCheckInCommand(unitId, member1Id, null), CancellationToken.None);
			});

			var task2 = Task.Run(async () =>
			{
				await using var db = new AcademyDbContext(options);
				var handler = new TraininApp.Application.Features.UnitCheckIns.RegisterUnitCheckInHandler(
					db,
					new UnitCheckInRepository(db),
					new TimelineService(db, fixedTime),
					new UnitOfWork(db),
					new AccessControlDomainService(),
					new AcademyUnitConcurrencyService(db),
					fixedTime);

				SignalReady();
				await startGate.Task;
				return await handler.Handle(new TraininApp.Application.Features.UnitCheckIns.RegisterUnitCheckInCommand(unitId, member2Id, null), CancellationToken.None);
			});

			await readyBarrier.Task;
			startGate.TrySetResult();
			var results = await Task.WhenAll(task1, task2);

			var succeeded = Assert.Single(results, r => r.IsSuccess);
			var rejected = Assert.Single(results, r => !r.IsSuccess);
			Assert.Equal("unit_capacity_exceeded", rejected.Error?.Code);

			await using var verifyDb = new AcademyDbContext(options);
			Assert.Equal(1, await verifyDb.UnitCheckIns.CountAsync(c => c.UnitId == unitId));
		}
		finally
		{
			await using var cleanupDb = new AcademyDbContext(options);
			await cleanupDb.Database.EnsureDeletedAsync();
		}
	}

	private sealed class FixedUtcTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}