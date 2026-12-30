using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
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
}
