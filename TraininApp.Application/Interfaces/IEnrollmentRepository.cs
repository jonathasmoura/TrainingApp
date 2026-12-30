using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Interfaces;

public interface IEnrollmentRepository : IRepository<Enrollment>
{
	Task<Enrollment?> GetWithInstallmentsAsync(Guid id, CancellationToken cancellationToken = default);
	Task<bool> HasOngoingEnrollmentAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<EnrollmentDto?> GetDetailsByIdAsync(Guid id, CancellationToken cancellationToken = default);
	Task<Enrollment?> GetActiveWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<PagedResult<EnrollmentSummaryDto>> ListPagedAsync(
		int page,
		int pageSize,
		Guid? memberId = null,
		Guid? homeUnitId = null,
		EEnrollmentStatus? status = null,
		CancellationToken cancellationToken = default);

	Task<List<Enrollment>> GetActiveCandidatesForExpirationAsync(
		DateOnly maxCandidateLocalDate,
		int batchSize = 200,
		CancellationToken cancellationToken = default);

	Task<Enrollment?> GetOngoingWithInstallmentsByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<(Guid HomeUnitId, Guid MemberId)?> GetUnitIdsAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
}

