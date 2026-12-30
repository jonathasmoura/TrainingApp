using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class ResourceOwnershipService(AcademyDbContext db) : IResourceOwnershipService
{
	public async Task<Guid?> GetCurrentMemberIdAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
	{
		var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
		if (!Guid.TryParse(subject, out var userId))
			return null;

		return await db.Members
			.AsNoTracking()
			.Where(member => member.UserId == userId)
			.Select(member => (Guid?)member.Id)
			.SingleOrDefaultAsync(cancellationToken);
	}

	public async Task<bool> CanAccessMemberAsync(Guid memberId, ClaimsPrincipal principal, CancellationToken cancellationToken = default)
	{
		if (principal.IsInRole(AppRoles.Admin) || principal.IsInRole(AppRoles.Professional)) return true;
		if (!principal.IsInRole(AppRoles.Member)) return false;

		var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
		return Guid.TryParse(subject, out var userId) &&
			await db.Members.AnyAsync(member => member.Id == memberId && member.UserId == userId, cancellationToken);
	}

	public async Task<bool> CanAccessEnrollmentAsync(Guid enrollmentId, ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
		await CanAccessMemberResourceAsync(
			principal,
			principal.IsInRole(AppRoles.Professional),
			db.Enrollments.Where(enrollment => enrollment.Id == enrollmentId).Select(enrollment => enrollment.MemberId),
			cancellationToken);

	public async Task<bool> CanAccessInstallmentAsync(Guid installmentId, ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
		await CanAccessMemberResourceAsync(
			principal,
			allowProfessional: false,
			db.Installments.Where(installment => installment.Id == installmentId).Select(installment => installment.Enrollment.MemberId),
			cancellationToken);

	public async Task<bool> CanAccessWorkoutPlanAsync(Guid workoutPlanId, ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
		await CanAccessMemberResourceAsync(
			principal,
			principal.IsInRole(AppRoles.Professional),
			db.WorkoutPlans.Where(workoutPlan => workoutPlan.Id == workoutPlanId).Select(workoutPlan => workoutPlan.MemberId),
			cancellationToken);

	public async Task<bool> CanAccessProfessionalAsync(Guid professionalId, ClaimsPrincipal principal, CancellationToken cancellationToken = default)
	{
		if (principal.IsInRole(AppRoles.Admin) || principal.IsInRole(AppRoles.Member)) return true;
		if (!principal.IsInRole(AppRoles.Professional)) return false;

		var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
		return Guid.TryParse(subject, out var userId) &&
			await db.Professionals.AnyAsync(professional => professional.Id == professionalId && professional.UserId == userId, cancellationToken);
	}

	public Task<bool> CanAccessUnitReportAsync(Guid unitId, bool includeFinancials, ClaimsPrincipal principal, CancellationToken cancellationToken = default)
	{
		if (principal.IsInRole(AppRoles.Admin))
			return Task.FromResult(true);

		if (!includeFinancials && principal.IsInRole(AppRoles.Professional))
			return Task.FromResult(true);

		return Task.FromResult(false);
	}

	private async Task<bool> CanAccessMemberResourceAsync(
		ClaimsPrincipal principal,
		bool allowProfessional,
		IQueryable<Guid> memberIds,
		CancellationToken cancellationToken)
	{
		if (principal.IsInRole(AppRoles.Admin)) return true;
		if (allowProfessional && principal.IsInRole(AppRoles.Professional)) return true;
		if (!principal.IsInRole(AppRoles.Member)) return false;

		var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
		return Guid.TryParse(subject, out var userId) &&
			await db.Members.AnyAsync(member => member.UserId == userId && memberIds.Contains(member.Id), cancellationToken);
	}

	public async Task<Guid?> GetCurrentProfessionalIdAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
	{
		var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
		if (!Guid.TryParse(subject, out var userId))
			return null;

		return await db.Professionals
			.AsNoTracking()
			.Where(professional => professional.UserId == userId)
			.Select(professional => (Guid?)professional.Id)
			.SingleOrDefaultAsync(cancellationToken);
	}
}
