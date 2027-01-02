using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TraininApp.Application.Dtos;
using TraininApp.Application.Features.Reports;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Tests.Integration;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class GetNetworkExecutiveReportHandlerTests
{
	private static DbContextOptions<AcademyDbContext> CreateSqliteOptions(SqliteConnection connection)
		=> new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlite(connection)
			.ReplaceService<IModelCustomizer, SqliteRowVersionModelCustomizer>()
			.Options;

	[Fact]
	public async Task Handle_WhenDatesAreInvalidOrOmitted_ValidatesAndDefaultsPeriod()
	{
		var repository = new FakeUnitReportReadRepository();
		var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 8, 1, 1, 30, 0, TimeSpan.Zero));
		var handler = new GetNetworkExecutiveReportHandler(repository, timeProvider);

		var missingEnd = await handler.Handle(new GetNetworkExecutiveReportQuery(new DateOnly(2026, 7, 1), null), CancellationToken.None);
		Assert.False(missingEnd.IsSuccess);
		Assert.Equal("invalid_date_range", missingEnd.Error?.Code);

		var invertedRange = await handler.Handle(new GetNetworkExecutiveReportQuery(new DateOnly(2026, 7, 20), new DateOnly(2026, 7, 10)), CancellationToken.None);
		Assert.False(invertedRange.IsSuccess);
		Assert.Equal("invalid_date_range", invertedRange.Error?.Code);

		var defaultRange = await handler.Handle(new GetNetworkExecutiveReportQuery(null, null), CancellationToken.None);
		Assert.True(defaultRange.IsSuccess);
		Assert.Equal(new DateOnly(2026, 7, 1), repository.CapturedFromDate);
		Assert.Equal(new DateOnly(2026, 7, 31), repository.CapturedToDate);
	}

	[Fact]
	public async Task GetNetworkExecutiveReportAsync_ConsolidatesMultiUnitTotalsAndPercentageShares()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTime(2026, 7, 15, 15, 0, 0, DateTimeKind.Utc);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();

			var unitA = new AcademyUnit("UN-A", "Unidade A", "11111111000191");
			var unitB = new AcademyUnit("UN-B", "Unidade B", "22222222000192");
			var user = CreateUser("share@test.local");
			var member = new Member(user.Id, "Membro Share", "12345678901", new DateOnly(1995, 1, 1), homeUnitId: unitA.Id);
			var plan = new Plan("Plano Share", 100m, 0m, 2, 5);
			var todayLocal = unitA.GetLocalDate(new DateTimeOffset(utcNow));

			var enrollment = new Enrollment(member.Id, plan.Id, unitA.Id, todayLocal, todayLocal.AddMonths(2), 100m);
			var paidA = new Installment(enrollment.Id, unitA.Id, 1, todayLocal, 750m);
			paidA.Settle(EPaymentMethod.Pix, utcNow);
			var paidB = new Installment(enrollment.Id, unitB.Id, 2, todayLocal, 250m);
			paidB.Settle(EPaymentMethod.Cash, utcNow);
			var overdueB = new Installment(enrollment.Id, unitB.Id, 3, todayLocal.AddDays(-3), 250m);
			overdueB.MarkAsOverdue(todayLocal, utcNow);

			enrollment.Installments.Add(paidA);
			enrollment.Installments.Add(paidB);
			enrollment.Installments.Add(overdueB);

			setupDb.Users.Add(user);
			setupDb.AcademyUnits.AddRange(unitA, unitB);
			setupDb.Members.Add(member);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.Add(enrollment);
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(new DateTimeOffset(utcNow)));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		Assert.Equal(2, report.TotalUnitsCount);
		Assert.Equal(2, report.ActiveUnitsCount);
		Assert.Equal(1000m, report.TotalSettledRevenue);
		Assert.Equal(250m, report.TotalOverdueRevenue);
		Assert.Equal(20.00m, report.NetworkDelinquencyRatePercentage);

		var rank1 = report.UnitsRanking[0];
		var rank2 = report.UnitsRanking[1];
		Assert.Equal("UN-A", rank1.UnitCode);
		Assert.Equal(1, rank1.Rank);
		Assert.True(rank1.IsActive);
		Assert.Equal(75.00m, rank1.RevenueSharePercentage);
		Assert.Equal("UN-B", rank2.UnitCode);
		Assert.Equal(2, rank2.Rank);
		Assert.True(rank2.IsActive);
		Assert.Equal(25.00m, rank2.RevenueSharePercentage);
		Assert.Equal(50.00m, rank2.DelinquencyRatePercentage);
	}
	[Fact]
	public async Task GetNetworkExecutiveReportAsync_OrdersRankingBySettledRevenueTieBreakingByCheckInsAndUnitName()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTime(2026, 7, 15, 15, 0, 0, DateTimeKind.Utc);
		var utcOffset = new DateTimeOffset(utcNow);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();

			var unitZeta = new AcademyUnit("UN-Z", "Zeta Unit", "11111111000191");
			var unitAlpha = new AcademyUnit("UN-A", "Alpha Unit", "22222222000192");
			var unitTopCheckIns = new AcademyUnit("UN-C", "Centro Unit", "33333333000193");

			var user = CreateUser("tie@test.local");
			var member = new Member(user.Id, "Membro Tie", "12345678901", new DateOnly(1995, 1, 1), homeUnitId: unitAlpha.Id);
			var plan = new Plan("Plano Tie", 100m, 0m, 1, 5);
			var todayLocal = unitAlpha.GetLocalDate(utcOffset);
			var enrollment = new Enrollment(member.Id, plan.Id, unitAlpha.Id, todayLocal, todayLocal.AddMonths(1), 100m);

			// Todas com a mesma receita liquidada (500m): desempate por check-ins (2 vs 1) e depois nome (Alpha vs Zeta)
			var p1 = new Installment(enrollment.Id, unitZeta.Id, 1, todayLocal, 500m);
			p1.Settle(EPaymentMethod.Pix, utcNow);
			var p2 = new Installment(enrollment.Id, unitAlpha.Id, 2, todayLocal, 500m);
			p2.Settle(EPaymentMethod.Pix, utcNow);
			var p3 = new Installment(enrollment.Id, unitTopCheckIns.Id, 3, todayLocal, 500m);
			p3.Settle(EPaymentMethod.Pix, utcNow);
			enrollment.Installments.Add(p1);
			enrollment.Installments.Add(p2);
			enrollment.Installments.Add(p3);

			setupDb.Users.Add(user);
			setupDb.AcademyUnits.AddRange(unitZeta, unitAlpha, unitTopCheckIns);
			setupDb.Members.Add(member);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.Add(enrollment);
			setupDb.UnitCheckIns.AddRange(
				new UnitCheckIn(unitTopCheckIns.Id, member.Id, enrollment.Id, utcOffset, todayLocal),
				new UnitCheckIn(unitTopCheckIns.Id, member.Id, enrollment.Id, utcOffset.AddDays(1), todayLocal.AddDays(1)),
				new UnitCheckIn(unitZeta.Id, member.Id, enrollment.Id, utcOffset, todayLocal),
				new UnitCheckIn(unitAlpha.Id, member.Id, enrollment.Id, utcOffset, todayLocal));
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(utcOffset));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		Assert.Equal(["UN-C", "UN-A", "UN-Z"], report.UnitsRanking.Select(u => u.UnitCode).ToArray());
		Assert.Equal([1, 2, 3], report.UnitsRanking.Select(u => u.Rank).ToArray());
	}

	[Fact]
	public async Task GetNetworkExecutiveReportAsync_PreservesHistoricalUnitRevenueAndCheckInsAfterMemberTransfer()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTime(2026, 7, 15, 15, 0, 0, DateTimeKind.Utc);
		var utcOffset = new DateTimeOffset(utcNow);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();

			var unitOrigin = new AcademyUnit("UN-ORIG", "Unidade Origem", "11111111000191");
			var unitDest = new AcademyUnit("UN-DEST", "Unidade Destino", "22222222000192");
			var user = CreateUser("transfer@test.local");
			var member = new Member(user.Id, "Aluno Transferido", "12345678901", new DateOnly(1994, 5, 10), homeUnitId: unitOrigin.Id);
			var plan = new Plan("Plano Transfer", 400m, 0m, 2, 5);
			var todayLocal = unitOrigin.GetLocalDate(utcOffset);

			var enrollment = new Enrollment(member.Id, plan.Id, unitOrigin.Id, todayLocal, todayLocal.AddMonths(2), 400m);
			var paidBeforeTransfer = new Installment(enrollment.Id, unitOrigin.Id, 1, todayLocal, 400m);
			paidBeforeTransfer.Settle(EPaymentMethod.Pix, utcNow);
			enrollment.Installments.Add(paidBeforeTransfer);

			var checkInBeforeTransfer = new UnitCheckIn(unitOrigin.Id, member.Id, enrollment.Id, utcOffset, todayLocal);

			// Transfere aluno e matrícula vigente para unitDest (não pode reescrever histórico da unitOrigin!)
			member.ChangeHomeUnit(unitDest.Id, utcNow);
			enrollment.ChangeHomeUnit(unitDest.Id, utcNow);

			setupDb.Users.Add(user);
			setupDb.AcademyUnits.AddRange(unitOrigin, unitDest);
			setupDb.Members.Add(member);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.Add(enrollment);
			setupDb.UnitCheckIns.Add(checkInBeforeTransfer);
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(utcOffset));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		var originItem = Assert.Single(report.UnitsRanking, u => u.UnitCode == "UN-ORIG");
		var destItem = Assert.Single(report.UnitsRanking, u => u.UnitCode == "UN-DEST");

		Assert.Equal(400m, originItem.SettledRevenue);
		Assert.Equal(1, originItem.CheckInsCount);
		Assert.Equal(0m, destItem.SettledRevenue);
		Assert.Equal(0, destItem.CheckInsCount);
	}
	[Fact]
	public async Task GetNetworkExecutiveReportAsync_IncludesInactiveUnitsWithHistoricalActivityInPeriod()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTime(2026, 7, 15, 15, 0, 0, DateTimeKind.Utc);
		var utcOffset = new DateTimeOffset(utcNow);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();

			var activeUnit = new AcademyUnit("UN-ACT", "Unidade Ativa", "11111111000191");
			var closedUnit = new AcademyUnit("UN-CLS", "Unidade Fechada", "22222222000192");
			var user = CreateUser("closed@test.local");
			var member = new Member(user.Id, "Aluno Closed", "12345678901", new DateOnly(1994, 5, 10), homeUnitId: closedUnit.Id);
			var plan = new Plan("Plano Closed", 350m, 0m, 1, 5);
			var todayLocal = closedUnit.GetLocalDate(utcOffset);

			var enrollment = new Enrollment(member.Id, plan.Id, closedUnit.Id, todayLocal, todayLocal.AddMonths(1), 350m);
			var paidClosed = new Installment(enrollment.Id, closedUnit.Id, 1, todayLocal, 350m);
			paidClosed.Settle(EPaymentMethod.Cash, utcNow);
			enrollment.Installments.Add(paidClosed);

			closedUnit.Deactivate(utcNow);

			setupDb.Users.Add(user);
			setupDb.AcademyUnits.AddRange(activeUnit, closedUnit);
			setupDb.Members.Add(member);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.Add(enrollment);
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(utcOffset));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		Assert.Equal(2, report.TotalUnitsCount);
		Assert.Equal(1, report.ActiveUnitsCount);
		Assert.Equal(350m, report.TotalSettledRevenue);

		var closedItem = Assert.Single(report.UnitsRanking, u => u.UnitCode == "UN-CLS");
		Assert.False(closedItem.IsActive);
		Assert.Equal(350m, closedItem.SettledRevenue);
		Assert.Equal(100.00m, closedItem.RevenueSharePercentage);
	}

	[Fact]
	public async Task GetNetworkExecutiveReportAsync_WhenNetworkHasNoSettledRevenue_ReturnsZeroPercentages()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTime(2026, 7, 15, 15, 0, 0, DateTimeKind.Utc);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();
			setupDb.AcademyUnits.Add(new AcademyUnit("UN-ZERO", "Unidade Sem Receita", "11111111000191"));
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(new DateTimeOffset(utcNow)));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		Assert.Equal(0m, report.TotalSettledRevenue);
		Assert.Equal(0m, report.NetworkDelinquencyRatePercentage);
		var item = Assert.Single(report.UnitsRanking);
		Assert.Equal(1, item.Rank);
		Assert.True(item.IsActive);
		Assert.Equal(0m, item.RevenueSharePercentage);
		Assert.Equal(0m, item.DelinquencyRatePercentage);
	}

	[Fact]
	public async Task GetNetworkExecutiveReportAsync_RespectsEachUnitTimeZoneAtPeriodBoundariesAndZeroActivityDimensions()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);

		// Pagamento em 2026-08-01 02:30:00 UTC:
		// - Em America/Sao_Paulo (-03:00) = 2026-07-31 23:30:00 (entra no limite final de Julho!)
		// - Em UTC (+00:00) = 2026-08-01 02:30:00 (fica fora de Julho!)
		var boundaryPaymentUtc = new DateTime(2026, 8, 1, 2, 30, 0, DateTimeKind.Utc);
		var seedUtc = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();

			var unitSp = new AcademyUnit("UN-SP", "Unidade Sao Paulo", "11111111000191", "America/Sao_Paulo");
			var unitUtc = new AcademyUnit("UN-UTC", "Unidade UTC", "22222222000192", "UTC");
			var user = CreateUser("tz@test.local");
			var member = new Member(user.Id, "Membro TZ", "12345678901", new DateOnly(1995, 1, 1), homeUnitId: unitSp.Id);
			var plan = new Plan("Plano TZ", 200m, 0m, 1, 5);
			var julyStart = new DateOnly(2026, 7, 1);

			var enrollment = new Enrollment(member.Id, plan.Id, unitSp.Id, julyStart, julyStart.AddMonths(1), 200m);

			// Receita sem check-ins em SP (no limite exato 23:30 local de 31/07)
			var paidSp = new Installment(enrollment.Id, unitSp.Id, 1, julyStart, 500m);
			paidSp.Settle(EPaymentMethod.Pix, boundaryPaymentUtc);

			// Pagamento no mesmo instante UTC em unidade UTC cai em 01/08 (fora de Julho), mas unidade UTC tem check-in sem receita
			var paidUtcOutOfJuly = new Installment(enrollment.Id, unitUtc.Id, 2, julyStart, 500m);
			paidUtcOutOfJuly.Settle(EPaymentMethod.Pix, boundaryPaymentUtc);

			enrollment.Installments.Add(paidSp);
			enrollment.Installments.Add(paidUtcOutOfJuly);

			setupDb.Users.Add(user);
			setupDb.AcademyUnits.AddRange(unitSp, unitUtc);
			setupDb.Members.Add(member);
			setupDb.Plans.Add(plan);
			setupDb.Enrollments.Add(enrollment);
			setupDb.UnitCheckIns.Add(new UnitCheckIn(unitUtc.Id, member.Id, enrollment.Id, new DateTimeOffset(seedUtc), new DateOnly(2026, 7, 15)));
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(new DateTimeOffset(seedUtc)));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		var spItem = Assert.Single(report.UnitsRanking, u => u.UnitCode == "UN-SP");
		Assert.Equal(500m, spItem.SettledRevenue);
		Assert.Equal(0, spItem.CheckInsCount);
		Assert.Equal(100.00m, spItem.RevenueSharePercentage);

		var utcItem = Assert.Single(report.UnitsRanking, u => u.UnitCode == "UN-UTC");
		Assert.Equal(0m, utcItem.SettledRevenue);
		Assert.Equal(1, utcItem.CheckInsCount);
		Assert.Equal(0m, utcItem.RevenueSharePercentage);
	}

	[Fact]
	public async Task GetNetworkExecutiveReportAsync_TieBreaksDeterministicallyByUnitCodeWhenNameRevenueAndCheckInsMatch()
	{
		await using var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();
		var options = CreateSqliteOptions(connection);
		var utcNow = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureCreatedAsync();

			var unitB = new AcademyUnit("UN-02", "Unidade Homonima", "11111111000191");
			var unitA = new AcademyUnit("UN-01", "Unidade Homonima", "22222222000192");

			setupDb.AcademyUnits.AddRange(unitB, unitA);
			await setupDb.SaveChangesAsync();
		}

		await using var readDb = new AcademyDbContext(options);
		var repository = new UnitReportReadRepository(readDb, new FixedTimeProvider(new DateTimeOffset(utcNow)));
		var report = await repository.GetNetworkExecutiveReportAsync(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

		Assert.Equal(["UN-01", "UN-02"], report.UnitsRanking.Select(u => u.UnitCode).ToArray());
		Assert.Equal([1, 2], report.UnitsRanking.Select(u => u.Rank).ToArray());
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

	private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}

	private sealed class FakeUnitReportReadRepository : IUnitReportReadRepository
	{
		public DateOnly CapturedFromDate { get; private set; }
		public DateOnly CapturedToDate { get; private set; }

		public Task<UnitExecutiveSummaryDto?> GetUnitExecutiveSummaryAsync(Guid unitId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> throw new NotImplementedException();

		public Task<UnitFinancialReportDto?> GetUnitFinancialReportAsync(Guid unitId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> throw new NotImplementedException();

		public Task<UnitOperationalReportDto?> GetUnitOperationalReportAsync(Guid unitId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> throw new NotImplementedException();

		public Task<NetworkExecutiveReportDto> GetNetworkExecutiveReportAsync(DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
		{
			CapturedFromDate = fromDate;
			CapturedToDate = toDate;
			return Task.FromResult(new NetworkExecutiveReportDto(fromDate, toDate, 0, 0, 0m, 0m, 0m, 0m, 0, 0, []));
		}
	}
}
