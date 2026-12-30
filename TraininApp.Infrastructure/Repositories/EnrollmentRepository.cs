using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class EnrollmentRepository(AcademyDbContext db) : Repository<Enrollment>(db), IEnrollmentRepository
{
	private readonly AcademyDbContext _db = db;

	public Task<Enrollment?> GetWithInstallmentsAsync(Guid id, CancellationToken cancellationToken = default)
		=> _db.Enrollments.Include(x => x.Installments).SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

	public Task<bool> HasOngoingEnrollmentAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> _db.Enrollments.AnyAsync(
			x => x.MemberId == memberId && (x.Status == EEnrollmentStatus.Active || x.Status == EEnrollmentStatus.Frozen),
			cancellationToken);

	public Task<EnrollmentDto?> GetDetailsByIdAsync(Guid id, CancellationToken cancellationToken = default)
		=> _db.Enrollments
			.AsNoTracking()
			.Where(e => e.Id == id)
			.Select(e => new EnrollmentDto(
				e.Id,
				e.MemberId,
				_db.Members.IgnoreQueryFilters().Where(m => m.Id == e.MemberId).Select(m => m.Name).FirstOrDefault() ?? string.Empty,
				e.PlanId,
				_db.Plans.IgnoreQueryFilters().Where(p => p.Id == e.PlanId).Select(p => p.Name).FirstOrDefault() ?? string.Empty,
				e.HomeUnitId,
				_db.AcademyUnits.IgnoreQueryFilters().Where(u => u.Id == e.HomeUnitId).Select(u => u.Name).FirstOrDefault() ?? string.Empty,
				e.StartDate,
				e.EndDate,
				e.AgreedMonthlyAmount,
				e.Status,
				e.Installments
					.OrderBy(i => i.InstallmentNumber)
					.Select(i => new InstallmentDto(
						i.Id,
						i.UnitId,
						i.InstallmentNumber,
						i.DueDate,
						i.Amount,
						i.IsCancellationFee,
						i.PaymentDate,
						i.PaymentMethod,
						i.Status))
					.ToList()))
			.SingleOrDefaultAsync(cancellationToken);

	public async Task<PagedResult<EnrollmentSummaryDto>> ListPagedAsync(
		int page,
		int pageSize,
		Guid? memberId = null,
		Guid? homeUnitId = null,
		EEnrollmentStatus? status = null,
		CancellationToken cancellationToken = default)
	{
		var query = _db.Enrollments.AsNoTracking();

		if (memberId.HasValue)
			query = query.Where(e => e.MemberId == memberId.Value);

		if (homeUnitId.HasValue)
			query = query.Where(e => e.HomeUnitId == homeUnitId.Value);

		if (status.HasValue)
			query = query.Where(e => e.Status == status.Value);

		var totalItems = await query.CountAsync(cancellationToken);

		var items = await query
			.OrderByDescending(e => e.StartDate)
			.ThenByDescending(e => e.CreatedAt)
			.Skip((page - 1) * pageSize)
			.Take(pageSize)
			.Select(e => new EnrollmentSummaryDto(
				e.Id,
				e.MemberId,
				_db.Members.IgnoreQueryFilters().Where(m => m.Id == e.MemberId).Select(m => m.Name).FirstOrDefault() ?? string.Empty,
				e.PlanId,
				_db.Plans.IgnoreQueryFilters().Where(p => p.Id == e.PlanId).Select(p => p.Name).FirstOrDefault() ?? string.Empty,
				e.HomeUnitId,
				_db.AcademyUnits.IgnoreQueryFilters().Where(u => u.Id == e.HomeUnitId).Select(u => u.Name).FirstOrDefault() ?? string.Empty,
				e.StartDate,
				e.EndDate,
				e.AgreedMonthlyAmount,
				e.Status,
				e.Installments.Count,
				e.Installments.Count(i => i.Status == EInstallmentStatus.Paid)))
			.ToListAsync(cancellationToken);

		return new PagedResult<EnrollmentSummaryDto>(items, page, pageSize, totalItems);
	}

	public Task<Enrollment?> GetActiveWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> _db.Enrollments
			.Include(e => e.Installments)
			.OrderByDescending(e => e.StartDate)
			.FirstOrDefaultAsync(e => e.MemberId == memberId && e.Status == EEnrollmentStatus.Active, cancellationToken);

	public Task<List<Enrollment>> GetActiveCandidatesForExpirationAsync(
		DateOnly maxCandidateLocalDate,
		int batchSize = 200,
		CancellationToken cancellationToken = default)
		=> _db.Enrollments
			.Where(e => e.Status == EEnrollmentStatus.Active && e.EndDate < maxCandidateLocalDate)
			.OrderBy(e => e.EndDate)
			.ThenBy(e => e.Id)
			.Take(batchSize)
			.ToListAsync(cancellationToken);

	public Task<Enrollment?> GetOngoingWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
		=> _db.Enrollments
			.Include(e => e.Installments)
			.OrderByDescending(e => e.StartDate)
			.ThenByDescending(e => e.CreatedAt)
			.FirstOrDefaultAsync(
				e => e.MemberId == memberId &&
					(e.Status == EEnrollmentStatus.Active ||
					 e.Status == EEnrollmentStatus.Pending ||
					 e.Status == EEnrollmentStatus.Frozen),
				cancellationToken);

	public async Task<(Guid HomeUnitId, Guid MemberId)?> GetUnitIdsAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
	{
		var info = await _db.Enrollments.IgnoreQueryFilters().AsNoTracking()
			.Where(e => e.Id == enrollmentId)
			.Select(e => new { e.HomeUnitId, e.MemberId })
			.SingleOrDefaultAsync(cancellationToken);

		return info is null ? null : (info.HomeUnitId, info.MemberId);
	}
}