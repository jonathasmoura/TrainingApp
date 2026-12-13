using TraininApp.Domain.Entities;
using TraininApp.Application.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Interfaces;

public interface IProfessionalRepository : IRepository<Professional>
{
	Task<IReadOnlyList<Professional>> ListAsync(CancellationToken cancellationToken = default);
	Task<PagedResult<Professional>> ListPagedAsync(int page, int pageSize, bool? active = null, EProfessionalStatus? status = null, string? specialty = null, string? search = null, CancellationToken cancellationToken = default);
	Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeProfessionalId = null, CancellationToken cancellationToken = default);
	Task<bool> ExistsByLicenseNumberAsync(string licenseNumber, Guid? excludeProfessionalId = null, CancellationToken cancellationToken = default);
	Task<bool> HasActiveWorkoutPlansAsync(Guid professionalId, CancellationToken cancellationToken = default);
	Task<Professional?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default);
	void Remove(Professional professional);
}

