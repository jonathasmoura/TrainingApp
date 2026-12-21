using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Application.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class ProfessionalRepository(AcademyDbContext db) : Repository<Professional>(db), IProfessionalRepository
{
	public async Task<IReadOnlyList<Professional>> ListAsync(CancellationToken cancellationToken = default) =>
		await Db.Professionals.Where(x => x.Active).AsNoTracking().ToListAsync(cancellationToken);

	public async Task<PagedResult<Professional>> ListPagedAsync(int page, int pageSize, bool? active = null, EProfessionalStatus? status = null, string? specialty = null, string? search = null, CancellationToken cancellationToken = default)
	{
		var query = Db.Professionals.AsNoTracking();
		if (active.HasValue) query = query.Where(x => x.Active == active.Value);
		if (status.HasValue) query = query.Where(x => x.Status == status.Value);
		if (!string.IsNullOrWhiteSpace(specialty))
		{
			var normalizedSpecialty = specialty.Trim().ToLower();
			query = query.Where(x => x.Specialty.ToLower().Contains(normalizedSpecialty));
		}
		if (!string.IsNullOrWhiteSpace(search))
		{
			var normalizedSearch = search.Trim().ToLower();
			query = query.Where(x => x.Name.ToLower().Contains(normalizedSearch) || x.LicenseNumber.ToLower().Contains(normalizedSearch));
		}
		var totalItems = await query.CountAsync(cancellationToken);
		var items = await query.OrderBy(x => x.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
		return new PagedResult<Professional>(items, page, pageSize, totalItems);
	}

	public Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeProfessionalId = null, CancellationToken cancellationToken = default)
	{
		var normalizedTaxId = taxId.Trim().ToLower();
		var query = Db.Professionals.Where(x => x.TaxId.ToLower() == normalizedTaxId);
		if (excludeProfessionalId.HasValue) query = query.Where(x => x.Id != excludeProfessionalId.Value);
		return query.AnyAsync(cancellationToken);
	}

	public Task<bool> ExistsByLicenseNumberAsync(string licenseNumber, Guid? excludeProfessionalId = null, CancellationToken cancellationToken = default)
	{
		var normalizedLicenseNumber = licenseNumber.Trim().ToLower();
		var query = Db.Professionals.Where(x => x.LicenseNumber.ToLower() == normalizedLicenseNumber);
		if (excludeProfessionalId.HasValue) query = query.Where(x => x.Id != excludeProfessionalId.Value);
		return query.AnyAsync(cancellationToken);
	}

	public Task<bool> HasActiveWorkoutPlansAsync(Guid professionalId, CancellationToken cancellationToken = default) =>
		Db.WorkoutPlans.AnyAsync(x => x.ProfessionalId == professionalId && x.Active, cancellationToken);

	public void Remove(Professional professional) => Db.Professionals.Remove(professional);

	public Task<Professional?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default) =>
		Db.Professionals.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
}
