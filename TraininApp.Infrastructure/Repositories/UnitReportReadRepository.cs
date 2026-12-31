using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class UnitReportReadRepository(
	AcademyDbContext dbContext,
	TimeProvider timeProvider) : IUnitReportReadRepository
{
	public async Task<UnitExecutiveSummaryDto?> GetUnitExecutiveSummaryAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default)
	{
		var unit = await dbContext.AcademyUnits
			.IgnoreQueryFilters()
			.AsNoTracking()
			.SingleOrDefaultAsync(u => u.Id == unitId, cancellationToken);

		if (unit is null)
			return null;

		var enrollmentStatuses = await dbContext.Enrollments
			.AsNoTracking()
			.Where(e => e.HomeUnitId == unitId && (e.Status == EEnrollmentStatus.Active || e.Status == EEnrollmentStatus.Frozen))
			.Select(e => e.Status)
			.ToListAsync(cancellationToken);

		var activeEnrollmentsCount = enrollmentStatuses.Count(s => s == EEnrollmentStatus.Active);
		var frozenEnrollmentsCount = enrollmentStatuses.Count(s => s == EEnrollmentStatus.Frozen);

		var minPaymentUtc = fromDate.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
		var maxPaymentUtc = toDate.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

		var paidRows = await dbContext.Installments
			.AsNoTracking()
			.Where(i => i.UnitId == unitId
				&& i.Status == EInstallmentStatus.Paid
				&& i.PaymentDate != null
				&& i.PaymentDate >= minPaymentUtc
				&& i.PaymentDate < maxPaymentUtc)
			.Select(i => new { i.Amount, PaymentDate = i.PaymentDate!.Value })
			.ToListAsync(cancellationToken);

		var settledRevenue = paidRows
			.Where(row =>
			{
				var utcOffset = new DateTimeOffset(DateTime.SpecifyKind(row.PaymentDate, DateTimeKind.Utc));
				var localPaidDate = unit.GetLocalDate(utcOffset);
				return localPaidDate >= fromDate && localPaidDate <= toDate;
			})
			.Sum(row => row.Amount);

		var openInstallmentRows = await dbContext.Installments
			.AsNoTracking()
			.Where(i => i.UnitId == unitId
				&& (i.Status == EInstallmentStatus.Pending || i.Status == EInstallmentStatus.Overdue)
				&& i.DueDate >= fromDate
				&& i.DueDate <= toDate)
			.Select(i => new { i.Status, i.Amount })
			.ToListAsync(cancellationToken);

		var pendingRevenue = openInstallmentRows
			.Where(row => row.Status == EInstallmentStatus.Pending)
			.Sum(row => row.Amount);

		var overdueRevenue = openInstallmentRows
			.Where(row => row.Status == EInstallmentStatus.Overdue)
			.Sum(row => row.Amount);

		var checkInsCount = await dbContext.UnitCheckIns
			.AsNoTracking()
			.CountAsync(c => c.UnitId == unitId
				&& c.LocalDate >= fromDate
				&& c.LocalDate <= toDate, cancellationToken);

		return new UnitExecutiveSummaryDto(
			unitId,
			fromDate,
			toDate,
			activeEnrollmentsCount,
			frozenEnrollmentsCount,
			settledRevenue,
			pendingRevenue,
			overdueRevenue,
			checkInsCount);
	}

	public async Task<UnitFinancialReportDto?> GetUnitFinancialReportAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default)
	{
		var unit = await dbContext.AcademyUnits
			.IgnoreQueryFilters()
			.AsNoTracking()
			.SingleOrDefaultAsync(u => u.Id == unitId, cancellationToken);

		if (unit is null)
			return null;

		var minPaymentUtc = fromDate.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
		var maxPaymentUtc = toDate.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

		var paidCandidates = await dbContext.Installments
			.AsNoTracking()
			.Where(i => i.UnitId == unitId
				&& i.Status == EInstallmentStatus.Paid
				&& i.PaymentDate != null
				&& i.PaymentDate >= minPaymentUtc
				&& i.PaymentDate < maxPaymentUtc)
			.Select(i => new
			{
				i.Amount,
				i.IsCancellationFee,
				i.PaymentMethod,
				PaymentDate = i.PaymentDate!.Value
			})
			.ToListAsync(cancellationToken);
		var settledInPeriod = paidCandidates
	.Where(row =>
	{
		var utcOffset = new DateTimeOffset(DateTime.SpecifyKind(row.PaymentDate, DateTimeKind.Utc));
		var localPaidDate = unit.GetLocalDate(utcOffset);
		return localPaidDate >= fromDate && localPaidDate <= toDate;
	})
	.ToList();

		var totalSettledRevenue = settledInPeriod.Sum(x => x.Amount);
		var cancellationFeeSettledRevenue = settledInPeriod.Where(x => x.IsCancellationFee).Sum(x => x.Amount);
		var regularSettledRevenue = totalSettledRevenue - cancellationFeeSettledRevenue;
		var settledInstallmentsCount = settledInPeriod.Count;

		var settledByPaymentMethod = settledInPeriod
			.Where(x => x.PaymentMethod.HasValue)
			.GroupBy(x => x.PaymentMethod!.Value)
			.OrderBy(g => g.Key)
			.Select(g => new PaymentMethodBreakdownDto(
				g.Key,
				g.Count(),
				g.Sum(x => x.Amount)))
			.ToList();

		var pendingRows = await dbContext.Installments
			.AsNoTracking()
			.Where(i => i.UnitId == unitId
				&& i.Status == EInstallmentStatus.Pending
				&& i.DueDate >= fromDate
				&& i.DueDate <= toDate)
			.Select(i => i.Amount)
			.ToListAsync(cancellationToken);

		var totalPendingRevenue = pendingRows.Sum();
		var pendingInstallmentsCount = pendingRows.Count;

		var todayLocal = unit.GetLocalDate(timeProvider.GetUtcNow());

		var overdueRows = await (
			from installment in dbContext.Installments.AsNoTracking()
			join enrollment in dbContext.Enrollments.IgnoreQueryFilters().AsNoTracking()
				on installment.EnrollmentId equals enrollment.Id
			join member in dbContext.Members.IgnoreQueryFilters().AsNoTracking()
				on enrollment.MemberId equals member.Id
			where installment.UnitId == unitId
				&& installment.Status == EInstallmentStatus.Overdue
				&& installment.DueDate >= fromDate
				&& installment.DueDate <= toDate
			orderby installment.DueDate ascending, installment.InstallmentNumber ascending
			select new
			{
				installment.Id,
				installment.EnrollmentId,
				MemberId = member.Id,
				MemberName = member.Name,
				installment.InstallmentNumber,
				installment.DueDate,
				installment.Amount,
				installment.IsCancellationFee
			})
			.ToListAsync(cancellationToken);

		var overdueInstallments = overdueRows
			.Select(row => new UnitOverdueInstallmentDto(
				row.Id,
				row.EnrollmentId,
				row.MemberId,
				row.MemberName,
				row.InstallmentNumber,
				row.DueDate,
				Math.Max(0, todayLocal.DayNumber - row.DueDate.DayNumber),
				row.Amount,
				row.IsCancellationFee))
			.ToList();

		var totalOverdueRevenue = overdueInstallments.Sum(x => x.Amount);
		var overdueInstallmentsCount = overdueInstallments.Count;

		var collectibleBase = totalSettledRevenue + totalOverdueRevenue;
		var delinquencyRatePercentage = collectibleBase > 0m
			? Math.Round((totalOverdueRevenue / collectibleBase) * 100m, 2, MidpointRounding.AwayFromZero)
			: 0m;

		return new UnitFinancialReportDto(
			UnitId: unit.Id,
			UnitName: unit.Name,
			FromDate: fromDate,
			ToDate: toDate,
			TotalSettledRevenue: totalSettledRevenue,
			RegularSettledRevenue: regularSettledRevenue,
			CancellationFeeSettledRevenue: cancellationFeeSettledRevenue,
			SettledInstallmentsCount: settledInstallmentsCount,
			TotalPendingRevenue: totalPendingRevenue,
			PendingInstallmentsCount: pendingInstallmentsCount,
			TotalOverdueRevenue: totalOverdueRevenue,
			OverdueInstallmentsCount: overdueInstallmentsCount,
			DelinquencyRatePercentage: delinquencyRatePercentage,
			SettledByPaymentMethod: settledByPaymentMethod,
			OverdueInstallments: overdueInstallments);
	}

	public async Task<UnitOperationalReportDto?> GetUnitOperationalReportAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default)
	{
		var unit = await dbContext.AcademyUnits
			.IgnoreQueryFilters()
			.AsNoTracking()
			.SingleOrDefaultAsync(u => u.Id == unitId, cancellationToken);

		if (unit is null)
			return null;

		var activeMembersCount = await dbContext.Members
			.AsNoTracking()
			.CountAsync(m => m.HomeUnitId == unitId, cancellationToken);

		var enrollmentStatuses = await dbContext.Enrollments
			.AsNoTracking()
			.Where(e => e.HomeUnitId == unitId && (e.Status == EEnrollmentStatus.Active || e.Status == EEnrollmentStatus.Frozen))
			.Select(e => e.Status)
			.ToListAsync(cancellationToken);

		var activeEnrollmentsCount = enrollmentStatuses.Count(s => s == EEnrollmentStatus.Active);
		var frozenEnrollmentsCount = enrollmentStatuses.Count(s => s == EEnrollmentStatus.Frozen);
		var checkInRows = await dbContext.UnitCheckIns
			.AsNoTracking()
			.Where(c => c.UnitId == unitId && c.LocalDate >= fromDate && c.LocalDate <= toDate)
			.Select(c => new { c.LocalDate, c.MemberId })
			.ToListAsync(cancellationToken);

		var totalCheckInsCount = checkInRows.Count;
		var uniqueMembersCheckedInCount = checkInRows.Select(c => c.MemberId).Distinct().Count();
		var totalDaysInPeriod = Math.Max(1, toDate.DayNumber - fromDate.DayNumber + 1);
		var averageDailyCheckIns = Math.Round((decimal)totalCheckInsCount / totalDaysInPeriod, 2, MidpointRounding.AwayFromZero);

		var dailyCheckIns = checkInRows
			.GroupBy(c => c.LocalDate)
			.OrderBy(g => g.Key)
			.Select(g => new UnitDailyCheckInSummaryDto(
				g.Key,
				g.Count(),
				g.Select(x => x.MemberId).Distinct().Count()))
			.ToList();

		var minTransferUtc = fromDate.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
		var maxTransferUtc = toDate.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
		var outboundMarker = $"de '{unitId}'";

		var transferEntries = await dbContext.TimelineEntries
			.AsNoTracking()
			.Where(t => t.EventType == "MemberHomeUnitTransferred"
				&& t.OccurredAtUtc >= minTransferUtc
				&& t.OccurredAtUtc < maxTransferUtc
				&& (t.RelatedEntityId == unitId || t.Description.Contains(outboundMarker)))
			.OrderByDescending(t => t.OccurredAtUtc)
			.ToListAsync(cancellationToken);

		var transfersInPeriod = transferEntries
			.Select(entry =>
			{
				var utcOffset = new DateTimeOffset(DateTime.SpecifyKind(entry.OccurredAtUtc, DateTimeKind.Utc));
				var localDate = unit.GetLocalDate(utcOffset);
				return new { Entry = entry, LocalDate = localDate };
			})
			.Where(x => x.LocalDate >= fromDate && x.LocalDate <= toDate)
			.ToList();

		var memberIds = transfersInPeriod
			.Where(x => x.Entry.MemberId.HasValue)
			.Select(x => x.Entry.MemberId!.Value)
			.Distinct()
			.ToList();

		var memberNames = await dbContext.Members
			.IgnoreQueryFilters()
			.AsNoTracking()
			.Where(m => memberIds.Contains(m.Id))
			.ToDictionaryAsync(m => m.Id, m => m.Name, cancellationToken);

		var parsedTransfers = transfersInPeriod
			.Select(x =>
			{
				var isInbound = x.Entry.RelatedEntityId == unitId;
				var direction = isInbound ? "Inbound" : "Outbound";
				var counterpartyId = ParseCounterpartyUnitId(x.Entry.Description, isInbound, x.Entry.RelatedEntityId);
				return new
				{
					x.Entry,
					x.LocalDate,
					Direction = direction,
					CounterpartyUnitId = counterpartyId
				};
			})
			.ToList();

		var counterpartyIds = parsedTransfers
			.Where(x => x.CounterpartyUnitId.HasValue)
			.Select(x => x.CounterpartyUnitId!.Value)
			.Distinct()
			.ToList();

		var unitNames = await dbContext.AcademyUnits
			.IgnoreQueryFilters()
			.AsNoTracking()
			.Where(u => counterpartyIds.Contains(u.Id))
			.ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);

		var transfers = parsedTransfers
			.Select(x => new UnitTransferHistoryItemDto(
				TimelineEntryId: x.Entry.Id,
				MemberId: x.Entry.MemberId ?? Guid.Empty,
				MemberName: x.Entry.MemberId.HasValue && memberNames.TryGetValue(x.Entry.MemberId.Value, out var mName) ? mName : string.Empty,
				Direction: x.Direction,
				CounterpartyUnitId: x.CounterpartyUnitId,
				CounterpartyUnitName: x.CounterpartyUnitId.HasValue && unitNames.TryGetValue(x.CounterpartyUnitId.Value, out var uName) ? uName : null,
				OccurredAtUtc: x.Entry.OccurredAtUtc,
				LocalDate: x.LocalDate))
			.ToList();

		var inboundTransfersCount = transfers.Count(t => t.Direction == "Inbound");
		var outboundTransfersCount = transfers.Count(t => t.Direction == "Outbound");

		return new UnitOperationalReportDto(
			UnitId: unit.Id,
			UnitName: unit.Name,
			FromDate: fromDate,
			ToDate: toDate,
			ActiveMembersCount: activeMembersCount,
			ActiveEnrollmentsCount: activeEnrollmentsCount,
			FrozenEnrollmentsCount: frozenEnrollmentsCount,
			TotalCheckInsCount: totalCheckInsCount,
			UniqueMembersCheckedInCount: uniqueMembersCheckedInCount,
			AverageDailyCheckIns: averageDailyCheckIns,
			InboundTransfersCount: inboundTransfersCount,
			OutboundTransfersCount: outboundTransfersCount,
			DailyCheckIns: dailyCheckIns,
			Transfers: transfers);
	}
	public async Task<NetworkExecutiveReportDto> GetNetworkExecutiveReportAsync(
	DateOnly fromDate,
	DateOnly toDate,
	CancellationToken cancellationToken = default)
	{
		var units = await dbContext.AcademyUnits
			.IgnoreQueryFilters()
			.AsNoTracking()
			.ToListAsync(cancellationToken);

		if (units.Count == 0)
		{
			return new NetworkExecutiveReportDto(
				FromDate: fromDate,
				ToDate: toDate,
				TotalUnitsCount: 0,
				ActiveUnitsCount: 0,
				TotalSettledRevenue: 0m,
				TotalPendingRevenue: 0m,
				TotalOverdueRevenue: 0m,
				NetworkDelinquencyRatePercentage: 0m,
				TotalCheckInsCount: 0,
				TotalUniqueMembersCheckedInCount: 0,
				UnitsRanking: []);
		}

		var unitsById = units.ToDictionary(u => u.Id);
		var minPaymentUtc = fromDate.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
		var maxPaymentUtc = toDate.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

		// Ancorado exclusivamente em Installment.UnitId (preserva identidade financeira histórica)
		var paidCandidates = await dbContext.Installments
			.AsNoTracking()
			.Where(i => i.Status == EInstallmentStatus.Paid
				&& i.PaymentDate != null
				&& i.PaymentDate >= minPaymentUtc
				&& i.PaymentDate < maxPaymentUtc)
			.Select(i => new
			{
				i.UnitId,
				i.Amount,
				PaymentDate = i.PaymentDate!.Value
			})
			.ToListAsync(cancellationToken);

		var settledByUnit = paidCandidates
			.Where(row =>
			{
				if (!unitsById.TryGetValue(row.UnitId, out var unit))
					return false;

				var utcOffset = new DateTimeOffset(DateTime.SpecifyKind(row.PaymentDate, DateTimeKind.Utc));
				var localPaidDate = unit.GetLocalDate(utcOffset);
				return localPaidDate >= fromDate && localPaidDate <= toDate;
			})
			.GroupBy(row => row.UnitId)
			.ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

		var openInstallments = await dbContext.Installments
			.AsNoTracking()
			.Where(i => (i.Status == EInstallmentStatus.Pending || i.Status == EInstallmentStatus.Overdue)
				&& i.DueDate >= fromDate
				&& i.DueDate <= toDate)
			.Select(i => new { i.UnitId, i.Status, i.Amount })
			.ToListAsync(cancellationToken);

		var pendingByUnit = openInstallments
			.Where(row => row.Status == EInstallmentStatus.Pending)
			.GroupBy(row => row.UnitId)
			.ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

		var overdueByUnit = openInstallments
			.Where(row => row.Status == EInstallmentStatus.Overdue)
			.GroupBy(row => row.UnitId)
			.ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

		// Ancorado exclusivamente em UnitCheckIn.UnitId (preserva identidade operacional histórica)
		var checkIns = await dbContext.UnitCheckIns
			.AsNoTracking()
			.Where(c => c.LocalDate >= fromDate && c.LocalDate <= toDate)
			.Select(c => new { c.UnitId, c.MemberId })
			.ToListAsync(cancellationToken);

		var checkInsCountByUnit = checkIns
			.GroupBy(c => c.UnitId)
			.ToDictionary(g => g.Key, g => g.Count());

		var uniqueMembersByUnit = checkIns
			.GroupBy(c => c.UnitId)
			.ToDictionary(g => g.Key, g => g.Select(x => x.MemberId).Distinct().Count());

		var totalSettledRevenue = settledByUnit.Values.Sum();
		var totalPendingRevenue = pendingByUnit.Values.Sum();
		var totalOverdueRevenue = overdueByUnit.Values.Sum();
		var networkCollectibleBase = totalSettledRevenue + totalOverdueRevenue;
		var networkDelinquencyRate = networkCollectibleBase > 0m
			? Math.Round((totalOverdueRevenue / networkCollectibleBase) * 100m, 2, MidpointRounding.AwayFromZero)
			: 0m;

		var totalCheckInsCount = checkIns.Count;
		var totalUniqueMembersCheckedInCount = checkIns.Select(c => c.MemberId).Distinct().Count();

		var orderedUnits = units
			.Select(unit =>
			{
				var settled = settledByUnit.GetValueOrDefault(unit.Id, 0m);
				var pending = pendingByUnit.GetValueOrDefault(unit.Id, 0m);
				var overdue = overdueByUnit.GetValueOrDefault(unit.Id, 0m);
				var collectible = settled + overdue;
				var delinquencyRate = collectible > 0m
					? Math.Round((overdue / collectible) * 100m, 2, MidpointRounding.AwayFromZero)
					: 0m;
				var revenueShare = totalSettledRevenue > 0m
					? Math.Round((settled / totalSettledRevenue) * 100m, 2, MidpointRounding.AwayFromZero)
					: 0m;

				return new
				{
					Unit = unit,
					Settled = settled,
					Pending = pending,
					Overdue = overdue,
					DelinquencyRate = delinquencyRate,
					RevenueShare = revenueShare,
					CheckInsCount = checkInsCountByUnit.GetValueOrDefault(unit.Id, 0),
					UniqueMembersCount = uniqueMembersByUnit.GetValueOrDefault(unit.Id, 0)
				};
			})
			.OrderByDescending(x => x.Settled)
			.ThenByDescending(x => x.CheckInsCount)
			.ThenBy(x => x.Unit.Name, StringComparer.Ordinal)
			.ThenBy(x => x.Unit.Code, StringComparer.Ordinal)
			.ThenBy(x => x.Unit.Id)
			.ToList();

		var ranking = orderedUnits
			.Select((item, index) => new NetworkUnitRankingItemDto(
				Rank: index + 1,
				UnitId: item.Unit.Id,
				UnitCode: item.Unit.Code,
				UnitName: item.Unit.Name,
				IsActive: item.Unit.Active,
				SettledRevenue: item.Settled,
				PendingRevenue: item.Pending,
				OverdueRevenue: item.Overdue,
				DelinquencyRatePercentage: item.DelinquencyRate,
				RevenueSharePercentage: item.RevenueShare,
				CheckInsCount: item.CheckInsCount,
				UniqueMembersCheckedInCount: item.UniqueMembersCount))
			.ToList();

		return new NetworkExecutiveReportDto(
			FromDate: fromDate,
			ToDate: toDate,
			TotalUnitsCount: units.Count,
			ActiveUnitsCount: units.Count(u => u.Active),
			TotalSettledRevenue: totalSettledRevenue,
			TotalPendingRevenue: totalPendingRevenue,
			TotalOverdueRevenue: totalOverdueRevenue,
			NetworkDelinquencyRatePercentage: networkDelinquencyRate,
			TotalCheckInsCount: totalCheckInsCount,
			TotalUniqueMembersCheckedInCount: totalUniqueMembersCheckedInCount,
			UnitsRanking: ranking);
	}

	private static Guid? ParseCounterpartyUnitId(string description, bool isInbound, Guid? relatedEntityId)
	{
		if (!isInbound)
			return relatedEntityId;

		const string prefix = "de '";
		var startIndex = description.IndexOf(prefix, StringComparison.Ordinal);
		if (startIndex < 0)
			return null;

		startIndex += prefix.Length;
		var endIndex = description.IndexOf('\'', startIndex);
		if (endIndex <= startIndex)
			return null;

		var rawGuid = description[startIndex..endIndex];
		return Guid.TryParse(rawGuid, out var parsed) ? parsed : null;
	}
}
