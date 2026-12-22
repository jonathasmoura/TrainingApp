using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class UnitReportReadRepository(AcademyDbContext dbContext) : IUnitReportReadRepository
{
	public async Task<UnitExecutiveSummaryDto?> GetUnitExecutiveSummaryAsync(
		Guid unitId,
		DateOnly fromDate,
		DateOnly toDate,
		CancellationToken cancellationToken = default)
	{
		var unit = await dbContext.AcademyUnits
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

		// Janela UTC ampla (+/- 1 dia) para filtrar no banco antes da conversão exata para a data local da unidade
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
}
