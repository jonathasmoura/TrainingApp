using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Reflection;
using TraininApp.Application.Features.UnitCheckIns;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Services;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;
using TraininApp.Tests.Integration;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class RegisterUnitCheckInGovernanceTests
{
	private static DbContextOptions<AcademyDbContext> CreateSqliteOptions(SqliteConnection connection)
		=> new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlite(connection)
			.ReplaceService<IModelCustomizer, SqliteRowVersionModelCustomizer>()
			.AddInterceptors(new SqliteRowVersionTestInterceptor())
			.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
			.Options;

	private static AcademyUnit CreateGovernedUnit(
		string code,
		string name,
		string taxId,
		TimeOnly? openingTime,
		TimeOnly? closingTime,
		int? maxSimultaneousCapacity,
		int defaultSessionDurationMinutes = 90)
	{
		var ctor = typeof(AcademyUnit)
			.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
			.OrderByDescending(c => c.GetParameters().Length)
			.First();

		var parameters = ctor.GetParameters();
		Assert.True(parameters.Length >= 8, "Construtor de AcademyUnit ainda não possui parâmetros de governança.");

		object?[] args =
		[
			code,
			name,
			taxId,
			AcademyUnit.DefaultTimeZoneId,
			openingTime,
			closingTime,
			maxSimultaneousCapacity,
			defaultSessionDurationMinutes,
			null
		];

		return (AcademyUnit)ctor.Invoke(args[..parameters.Length]);
	}

	private static RegisterUnitCheckInHandler CreateHandler(AcademyDbContext db, TimeProvider timeProvider)
	{
		var ctor = typeof(RegisterUnitCheckInHandler)
			.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
			.OrderByDescending(c => c.GetParameters().Length)
			.First();

		var parameters = ctor.GetParameters();
		object?[] args = parameters.Length >= 7
			? [db, new UnitCheckInRepository(db), new TimelineService(db, timeProvider), new UnitOfWork(db), new AccessControlDomainService(), new AcademyUnitConcurrencyService(db), timeProvider]
			: [db, new UnitCheckInRepository(db), new TimelineService(db, timeProvider), new UnitOfWork(db), new AccessControlDomainService(), timeProvider];

		return (RegisterUnitCheckInHandler)ctor.Invoke(args);
	}

	[Fact]
	public async Task Handle_WhenUnitIsClosedInLocalTime_ReturnsUnitClosedFailure()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);

		// 08:00 UTC => 05:00 BRT (unidade abre às 06:00)
		var closedUtc = new DateTimeOffset(2026, 7, 15, 8, 0, 0, TimeSpan.Zero);

		Guid unitId;
		Guid memberId;

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();
			var unit = CreateGovernedUnit("UN-CLS", "Unidade Fechada Horario", "11111111000191", new TimeOnly(6, 0), new TimeOnly(22, 0), 10);
			var user = CreateUser("closed-hour@test.local");
			var member = new Member(user.Id, "Aluno Madrugada", "12345678901", new DateOnly(1995, 1, 1), homeUnitId: unit.Id);
			member.SignParQ(closedUtc.UtcDateTime);
			var plan = new Plan("Plano Standard", 150m, 0m, 1, 5);
			var todayLocal = unit.GetLocalDate(closedUtc);
			var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);

			setupDb.Users.Add(user);
			setupDb.AcademyUnits.Add(unit);
			setupDb.Members.Add(member);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.Add(enrollment);
			await setupDb.SaveChangesAsync();

			unitId = unit.Id;
			memberId = member.Id;
		}

		await using var db = new AcademyDbContext(options);
		var handler = CreateHandler(db, new FixedTimeProvider(closedUtc));
		var result = await handler.Handle(new RegisterUnitCheckInCommand(unitId, memberId, null), CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("unit_closed", result.Error?.Code);
	}

	[Fact]
	public async Task Handle_WhenCapacityIsFullInActiveWindow_BlocksNewCheckInUntilWindowExpires()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);

		// Capacidade = 1, duração da sessão = 60 minutos
		var firstCheckInUtc = new DateTimeOffset(2026, 7, 15, 13, 0, 0, TimeSpan.Zero); // 10:00 BRT

		Guid unitId;
		Guid member1Id;
		Guid member2Id;

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();
			var unit = CreateGovernedUnit("UN-CAP", "Unidade Capacidade 1", "22222222000192", new TimeOnly(6, 0), new TimeOnly(22, 0), maxSimultaneousCapacity: 1, defaultSessionDurationMinutes: 60);
			var user1 = CreateUser("m1@test.local");
			var user2 = CreateUser("m2@test.local");
			var member1 = new Member(user1.Id, "Aluno 1", "11122233344", new DateOnly(1995, 1, 1), homeUnitId: unit.Id);
			var member2 = new Member(user2.Id, "Aluno 2", "55566677788", new DateOnly(1996, 2, 2), homeUnitId: unit.Id);
			member1.SignParQ(firstCheckInUtc.UtcDateTime);
			member2.SignParQ(firstCheckInUtc.UtcDateTime);

			var plan = new Plan("Plano Cap", 150m, 0m, 1, 5);
			var todayLocal = unit.GetLocalDate(firstCheckInUtc);
			var enr1 = new Enrollment(member1.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);
			var enr2 = new Enrollment(member2.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);

			setupDb.Users.AddRange(user1, user2);
			setupDb.AcademyUnits.Add(unit);
			setupDb.Members.AddRange(member1, member2);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.AddRange(enr1, enr2);
			await setupDb.SaveChangesAsync();

			unitId = unit.Id;
			member1Id = member1.Id;
			member2Id = member2.Id;
		}

		// 1. Aluno 1 entra às 10:00 BRT => ocupa a única vaga (1/1)
		await using (var db1 = new AcademyDbContext(options))
		{
			var handler1 = CreateHandler(db1, new FixedTimeProvider(firstCheckInUtc));
			var res1 = await handler1.Handle(new RegisterUnitCheckInCommand(unitId, member1Id, null), CancellationToken.None);
			Assert.True(res1.IsSuccess, res1.Error?.Message);
		}

		// 2. Aluno 2 tenta entrar 30 min depois (10:30 BRT, ainda dentro da janela de 60 min) => bloqueado
		await using (var db2 = new AcademyDbContext(options))
		{
			var handler2 = CreateHandler(db2, new FixedTimeProvider(firstCheckInUtc.AddMinutes(30)));
			var res2 = await handler2.Handle(new RegisterUnitCheckInCommand(unitId, member2Id, null), CancellationToken.None);
			Assert.False(res2.IsSuccess);
			Assert.Equal("unit_capacity_exceeded", res2.Error?.Code);
		}

		// 3. Aluno 2 tenta entrar 61 min depois (11:01 BRT, janela do Aluno 1 expirou) => vaga liberada!
		await using (var db3 = new AcademyDbContext(options))
		{
			var handler3 = CreateHandler(db3, new FixedTimeProvider(firstCheckInUtc.AddMinutes(61)));
			var res3 = await handler3.Handle(new RegisterUnitCheckInCommand(unitId, member2Id, null), CancellationToken.None);
			Assert.True(res3.IsSuccess, res3.Error?.Message);
		}
	}

	[Fact]
	public async Task Handle_WhenConcurrentRequestsCompeteForLastCapacitySlot_AllowsOnlyOneCheckIn()
	{
		var sharedDbName = $"Data Source=file:cap_race_{Guid.NewGuid():N}?mode=memory&cache=shared";
		await using var keeper = new SqliteConnection(sharedDbName);
		await keeper.OpenAsync();

		DbContextOptions<AcademyDbContext> BuildSharedOptions()
			=> new DbContextOptionsBuilder<AcademyDbContext>()
				.UseSqlite(sharedDbName)
				.ReplaceService<IModelCustomizer, SqliteRowVersionModelCustomizer>()
				.AddInterceptors(new SqliteRowVersionTestInterceptor())
				.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
				.Options;

		var checkInUtc = new DateTimeOffset(2026, 7, 15, 14, 0, 0, TimeSpan.Zero); // 11:00 BRT
		Guid unitId;
		Guid member1Id;
		Guid member2Id;

		await using (var setupDb = new AcademyDbContext(BuildSharedOptions()))
		{
			await setupDb.Database.EnsureCreatedAsync();
			var unit = CreateGovernedUnit("UN-RACE", "Unidade Race Cap", "33333333000193", new TimeOnly(6, 0), new TimeOnly(22, 0), maxSimultaneousCapacity: 1);
			var user1 = CreateUser("race1@test.local");
			var user2 = CreateUser("race2@test.local");
			var member1 = new Member(user1.Id, "Aluno Race 1", "11122233344", new DateOnly(1995, 1, 1), homeUnitId: unit.Id);
			var member2 = new Member(user2.Id, "Aluno Race 2", "55566677788", new DateOnly(1996, 2, 2), homeUnitId: unit.Id);
			member1.SignParQ(checkInUtc.UtcDateTime);
			member2.SignParQ(checkInUtc.UtcDateTime);

			var plan = new Plan("Plano Race", 150m, 0m, 1, 5);
			var todayLocal = unit.GetLocalDate(checkInUtc);
			var enr1 = new Enrollment(member1.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);
			var enr2 = new Enrollment(member2.Id, plan.Id, unit.Id, todayLocal, todayLocal.AddMonths(1), 150m);

			setupDb.Users.AddRange(user1, user2);
			setupDb.AcademyUnits.Add(unit);
			setupDb.Members.AddRange(member1, member2);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.AddRange(enr1, enr2);
			await setupDb.SaveChangesAsync();

			unitId = unit.Id;
			member1Id = member1.Id;
			member2Id = member2.Id;
		}

		var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var readyCount = 0;
		var allReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		void SignalReady()
		{
			if (Interlocked.Increment(ref readyCount) == 2)
				allReady.TrySetResult();
		}

		var task1 = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(BuildSharedOptions());
			var handler = CreateHandler(db, new FixedTimeProvider(checkInUtc));
			SignalReady();
			await allReady.Task;
			await startGate.Task;
			return await handler.Handle(new RegisterUnitCheckInCommand(unitId, member1Id, null), CancellationToken.None);
		});

		var task2 = Task.Run(async () =>
		{
			await using var db = new AcademyDbContext(BuildSharedOptions());
			var handler = CreateHandler(db, new FixedTimeProvider(checkInUtc));
			SignalReady();
			await allReady.Task;
			await startGate.Task;
			return await handler.Handle(new RegisterUnitCheckInCommand(unitId, member2Id, null), CancellationToken.None);
		});

		await allReady.Task;
		startGate.TrySetResult();
		var results = await Task.WhenAll(task1, task2);

		var succeeded = Assert.Single(results, r => r.IsSuccess);
		var rejected = Assert.Single(results, r => !r.IsSuccess);
		Assert.Equal("unit_capacity_exceeded", rejected.Error?.Code);

		await using var verifyDb = new AcademyDbContext(BuildSharedOptions());
		Assert.Equal(1, await verifyDb.UnitCheckIns.CountAsync(c => c.UnitId == unitId));
	}

	private static ApplicationUser CreateUser(string email) => new()
	{
		Id = Guid.CreateVersion7(),
		UserName = email,
		NormalizedUserName = email.ToUpperInvariant(),
		Email = email,
		NormalizedEmail = email.ToUpperInvariant(),
		SecurityStamp = Guid.NewGuid().ToString()
	};

	[Fact]
	public async Task UpdateAcademyUnit_WhenLegacyCallerOmitsGovernance_PreservesExistingOperationalSettings()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);

		Guid unitId;
		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();
			var unit = new AcademyUnit(
				"UN-LEG",
				"Unidade Original",
				"44444444000194",
				AcademyUnit.DefaultTimeZoneId,
				openingTime: new TimeOnly(6, 30),
				closingTime: new TimeOnly(21, 30),
				maxSimultaneousCapacity: 45,
				defaultSessionDurationMinutes: 75);

			setupDb.AcademyUnits.Add(unit);
			await setupDb.SaveChangesAsync();
			unitId = unit.Id;
		}

		await using (var updateDb = new AcademyDbContext(options))
		{
			var handler = new TraininApp.Application.Features.AcademyUnits.UpdateAcademyUnitCommandHandler(
				new AcademyUnitRepository(updateDb),
				new TimelineService(updateDb, new FixedTimeProvider(utcNow)),
				new UnitOfWork(updateDb),
				new FixedTimeProvider(utcNow));

			// Chamada legada com apenas os 5 parâmetros posicionais originais
			var result = await handler.Handle(
				new TraininApp.Application.Features.AcademyUnits.UpdateAcademyUnitCommand(
					unitId,
					"UN-LEG",
					"Unidade Renomeada",
					"44444444000194",
					AcademyUnit.DefaultTimeZoneId),
				CancellationToken.None);

			Assert.True(result.IsSuccess, result.Error?.Message);
			Assert.Equal("Unidade Renomeada", result.Value!.Name);
			Assert.Equal(new TimeOnly(6, 30), result.Value.OpeningTime);
			Assert.Equal(new TimeOnly(21, 30), result.Value.ClosingTime);
			Assert.Equal(45, result.Value.MaxSimultaneousCapacity);
			Assert.Equal(75, result.Value.DefaultSessionDurationMinutes);
		}
	}

	private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}

