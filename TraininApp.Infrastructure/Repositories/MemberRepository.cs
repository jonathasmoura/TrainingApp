using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Application.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class MemberRepository(AcademyDbContext db) : Repository<Member>(db), IMemberRepository
{
	public async Task<IReadOnlyList<Member>> ListAsync(CancellationToken cancellationToken = default) =>
		await Db.Members.Where(x => x.Active).AsNoTracking().ToListAsync(cancellationToken);

	public async Task<PagedResult<Member>> ListPagedAsync(
		int page,
		int pageSize,
		bool? active = null,
		bool? parQSigned = null,
		string? search = null,
		Guid? homeUnitId = null,
		CancellationToken cancellationToken = default)
	{
		var query = Db.Members.AsNoTracking();
		if (active.HasValue) query = query.Where(x => x.Active == active.Value);
		if (parQSigned.HasValue) query = query.Where(x => x.ParQSigned == parQSigned.Value);
		if (homeUnitId.HasValue) query = query.Where(x => x.HomeUnitId == homeUnitId.Value);
		if (!string.IsNullOrWhiteSpace(search))
		{
			var normalizedSearch = search.Trim().ToLower();
			query = query.Where(x => x.Name.ToLower().Contains(normalizedSearch) || x.TaxId.ToLower().Contains(normalizedSearch));
		}
		var totalItems = await query.CountAsync(cancellationToken);
		var items = await query.OrderBy(x => x.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
		return new PagedResult<Member>(items, page, pageSize, totalItems);
	}

	public Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeMemberId = null, CancellationToken cancellationToken = default)
	{
		var normalizedTaxId = taxId.Trim().ToLower();
		var query = Db.Members.Where(x => x.TaxId.ToLower() == normalizedTaxId);
		if (excludeMemberId.HasValue) query = query.Where(x => x.Id != excludeMemberId.Value);
		return query.AnyAsync(cancellationToken);
	}

	public async Task<bool> HasActiveEnrollmentsOrPendingInstallmentsAsync(Guid memberId, CancellationToken cancellationToken = default)
	{
		if (await Db.Enrollments.AnyAsync(x => x.MemberId == memberId && x.Status == EEnrollmentStatus.Active, cancellationToken)) return true;
		return await Db.Installments.AnyAsync(x => x.Enrollment.MemberId == memberId && (x.Status == EInstallmentStatus.Pending || x.Status == EInstallmentStatus.Overdue), cancellationToken);
	}

	public void Remove(Member member) => Db.Members.Remove(member);

	public Task<Member?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) =>
		Db.Members.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

	public Task<Guid?> GetHomeUnitIdAsync(Guid memberId, CancellationToken cancellationToken = default) =>
		Db.Members.IgnoreQueryFilters().AsNoTracking()
			.Where(x => x.Id == memberId)
			.Select(x => (Guid?)x.HomeUnitId)
			.SingleOrDefaultAsync(cancellationToken);
}