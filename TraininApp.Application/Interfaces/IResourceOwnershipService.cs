using System.Security.Claims;

namespace TraininApp.Application.Interfaces;

public interface IResourceOwnershipService
{
	Task<Guid?> GetCurrentMemberIdAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<Guid?> GetCurrentProfessionalIdAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<bool> CanAccessMemberAsync(Guid memberId, ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<bool> CanAccessEnrollmentAsync(Guid enrollmentId, ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<bool> CanAccessInstallmentAsync(Guid installmentId, ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<bool> CanAccessWorkoutPlanAsync(Guid workoutPlanId, ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<bool> CanAccessProfessionalAsync(Guid professionalId, ClaimsPrincipal principal, CancellationToken cancellationToken = default);
	Task<bool> CanAccessUnitReportAsync(Guid unitId, bool includeFinancials, ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}