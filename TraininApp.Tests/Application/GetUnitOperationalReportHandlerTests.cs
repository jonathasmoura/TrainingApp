using TraininApp.Application.Dtos;
using TraininApp.Application.DTOs;
using TraininApp.Application.Features.Reports;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class GetUnitOperationalReportHandlerTests
{
	[Fact]
	public async Task Handle_WhenDatesOmitted_DefaultsToCurrentMonthInUnitTimeZone()
	{
		// 2026-06-01 01:30:00 UTC => 2026-05-31 22:30:00 em America/Sao_Paulo (-03:00)
		var utcNow = new DateTimeOffset(2026, 6, 1, 1, 30, 0, TimeSpan.Zero);
		var expectedFrom = new DateOnly(2026, 5, 1);
		var expectedTo = new DateOnly(2026, 5, 31);

		var unit = new AcademyUnit("SP-01", "Unidade Paulista", "11222333000181", "America/Sao_Paulo");
		var expectedReport = new UnitOperationalReportDto(
			UnitId: unit.Id,
			UnitName: unit.Name,
			FromDate: expectedFrom,
			ToDate: expectedTo,
			ActiveMembersCount: 42,
			ActiveEnrollmentsCount: 38,
			FrozenEnrollmentsCount: 4,
			TotalCheckInsCount: 310,
			UniqueMembersCheckedInCount: 35,
			AverageDailyCheckIns: 10m,
			InboundTransfersCount: 3,
			OutboundTransfersCount: 1,
			DailyCheckIns:
			[
				new UnitDailyCheckInSummaryDto(new DateOnly(2026, 5, 10), 14, 14)
			],
			Transfers: []);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(unit);
		harness.Reports.SeedOperationalReport(expectedReport);

		var handler = harness.CreateHandler();
		var result = await handler.Handle(new GetUnitOperationalReportQuery(unit.Id, null, null), CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(expectedFrom, result.Value!.FromDate);
		Assert.Equal(expectedTo, result.Value.ToDate);
		Assert.Equal(310, result.Value.TotalCheckInsCount);
		Assert.Equal(3, result.Value.InboundTransfersCount);
		Assert.Equal(1, result.Value.OutboundTransfersCount);
	}

	[Fact]
	public async Task Handle_WhenUnitIsInactive_StillReturnsHistoricalOperationalReport()
	{
		var utcNow = new DateTimeOffset(2026, 8, 15, 14, 0, 0, TimeSpan.Zero);
		var inactiveUnit = new AcademyUnit("UNIT-OLD", "Unidade Encerrada", "11222333000181");
		inactiveUnit.Deactivate(utcNow.UtcDateTime);

		var fromDate = new DateOnly(2026, 7, 1);
		var toDate = new DateOnly(2026, 7, 31);
		var expectedReport = new UnitOperationalReportDto(
			UnitId: inactiveUnit.Id,
			UnitName: inactiveUnit.Name,
			FromDate: fromDate,
			ToDate: toDate,
			ActiveMembersCount: 0,
			ActiveEnrollmentsCount: 0,
			FrozenEnrollmentsCount: 0,
			TotalCheckInsCount: 95,
			UniqueMembersCheckedInCount: 20,
			AverageDailyCheckIns: 3.06m,
			InboundTransfersCount: 0,
			OutboundTransfersCount: 18,
			DailyCheckIns: [],
			Transfers: []);

		var harness = new TestHarness(utcNow);
		harness.Units.Add(inactiveUnit);
		harness.Reports.SeedOperationalReport(expectedReport);

		var handler = harness.CreateHandler();
		var result = await handler.Handle(new GetUnitOperationalReportQuery(inactiveUnit.Id, fromDate, toDate), CancellationToken.None);

		Assert.True(result.IsSuccess, result.Error?.Message);
		Assert.Equal(inactiveUnit.Id, result.Value!.UnitId);
		Assert.Equal(95, result.Value.TotalCheckInsCount);
		Assert.Equal(18, result.Value.OutboundTransfersCount);
	}
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task Handle_WhenOnlyOneDateProvided_ReturnsInvalidDateRangeFailure(bool hasFrom, bool hasTo)
	{
		var utcNow = new DateTimeOffset(2026, 8, 15, 14, 0, 0, TimeSpan.Zero);
		var harness = new TestHarness(utcNow);
		var handler = harness.CreateHandler();

		var from = hasFrom ? new DateOnly(2026, 8, 1) : (DateOnly?)null;
		var to = hasTo ? new DateOnly(2026, 8, 15) : (DateOnly?)null;

		var result = await handler.Handle(new GetUnitOperationalReportQuery(Guid.CreateVersion7(), from, to), CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("invalid_date_range", result.Error!.Code);
	}

	[Fact]
	public async Task Handle_WhenFromDateAfterToDate_ReturnsInvalidDateRangeFailure()
	{
		var utcNow = new DateTimeOffset(2026, 8, 15, 14, 0, 0, TimeSpan.Zero);
		var harness = new TestHarness(utcNow);
		var handler = harness.CreateHandler();

		var result = await handler.Handle(
			new GetUnitOperationalReportQuery(Guid.CreateVersion7(), new DateOnly(2026, 8, 20), new DateOnly(2026, 8, 10)),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("invalid_date_range", result.Error!.Code);
	}

	[Fact]
	public async Task Handle_WhenUnitDoesNotExist_ReturnsUnitNotFoundFailure()
	{
		var utcNow = new DateTimeOffset(2026, 8, 15, 14, 0, 0, TimeSpan.Zero);
		var harness = new TestHarness(utcNow);
		var handler = harness.CreateHandler();

		var result = await handler.Handle(
			new GetUnitOperationalReportQuery(Guid.CreateVersion7(), new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 15)),
			CancellationToken.None);

		Assert.False(result.IsSuccess);
		Assert.Equal("unit_not_found", result.Error!.Code);
	}

	private sealed class TestHarness(DateTimeOffset fixedUtcNow)
	{
		public FakeTimeProvider TimeProvider { get; } = new(fixedUtcNow);
		public FakeAcademyUnitRepository Units { get; } = new();
		public FakeUnitReportReadRepository Reports { get; } = new();

		public GetUnitOperationalReportHandler CreateHandler() => new(Units, Reports, TimeProvider);
	}

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}

	private sealed class FakeAcademyUnitRepository : IAcademyUnitRepository
	{
		private readonly Dictionary<Guid, AcademyUnit> _items = [];
		public void Add(AcademyUnit unit) => _items[unit.Id] = unit;
		public void Update(AcademyUnit unit) => _items[unit.Id] = unit;
		public Task<AcademyUnit?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.TryGetValue(id, out var u) && u.Active ? u : null);
		public Task<AcademyUnit?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_items.GetValueOrDefault(id));
		public Task<IReadOnlyList<AcademyUnit>> ListActiveAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AcademyUnit>>(_items.Values.Where(u => u.Active).ToList());
		public Task<IReadOnlyDictionary<Guid, AcademyUnit>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, AcademyUnit>>(new Dictionary<Guid, AcademyUnit>());
		public Task<bool> ExistsActiveAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> ExistsCodeAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> ExistsTaxIdAsync(string normalizedTaxId, Guid? excludeId = null, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> HasActiveDependenciesAsync(Guid unitId, CancellationToken cancellationToken = default) => Task.FromResult(false);
		public Task<bool> TryDeactivateIfNoActiveDependenciesAsync(AcademyUnit unit, DateTime utcNow, CancellationToken cancellationToken = default) => Task.FromResult(false);
	}

	private sealed class FakeUnitReportReadRepository : IUnitReportReadRepository
	{
		private readonly Dictionary<(Guid UnitId, DateOnly From, DateOnly To), UnitOperationalReportDto> _operationalReports = [];

		public void SeedOperationalReport(UnitOperationalReportDto report)
			=> _operationalReports[(report.UnitId, report.FromDate, report.ToDate)] = report;

		public Task<UnitExecutiveSummaryDto?> GetUnitExecutiveSummaryAsync(Guid unitId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> Task.FromResult<UnitExecutiveSummaryDto?>(null);

		public Task<UnitFinancialReportDto?> GetUnitFinancialReportAsync(Guid unitId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> Task.FromResult<UnitFinancialReportDto?>(null);

		public Task<UnitOperationalReportDto?> GetUnitOperationalReportAsync(Guid unitId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> Task.FromResult(_operationalReports.GetValueOrDefault((unitId, fromDate, toDate)));

		public Task<NetworkExecutiveReportDto> GetNetworkExecutiveReportAsync(DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
			=> Task.FromResult(new NetworkExecutiveReportDto(fromDate, toDate, 0, 0, 0m, 0m, 0m, 0m, 0, 0, []));
	}
}
