using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
namespace TraininApp.Infrastructure.Services;

public sealed class SoftDeleteCascadeService(AcademyDbContext db, UserManager<ApplicationUser> userManager) : ISoftDeleteCascadeService
{
	public async Task CascadeMemberDeactivationAsync(Member member, CancellationToken cancellationToken = default)
	{
		member.Deactivate();

		var workoutPlans = await db.WorkoutPlans
			.Include(x => x.Items)
			.Where(x => x.MemberId == member.Id)
			.ToListAsync(cancellationToken);

		foreach (var plan in workoutPlans)
		{
			plan.Deactivate();
			foreach (var item in plan.Items)
			{
				item.Deactivate();
			}
		}

		await LockUserAndRevokeTokensAsync(member.UserId, cancellationToken);
	}

	public async Task CascadeMemberReactivationAsync(Member member, CancellationToken cancellationToken = default)
	{
		member.Reactivate();
		await UnlockUserAsync(member.UserId, cancellationToken);
	}

	public async Task CascadeProfessionalDeactivationAsync(Professional professional, CancellationToken cancellationToken = default)
	{
		professional.Deactivate();
		professional.Update(professional.Name, professional.LicenseExpirationDate, EProfessionalStatus.Inactive, professional.Specialty);

		await LockUserAndRevokeTokensAsync(professional.UserId, cancellationToken);
	}

	public async Task CascadeProfessionalReactivationAsync(Professional professional, CancellationToken cancellationToken = default)
	{
		professional.Reactivate();
		professional.Update(professional.Name, professional.LicenseExpirationDate, EProfessionalStatus.Active, professional.Specialty);

		await UnlockUserAsync(professional.UserId, cancellationToken);
	}

	private async Task LockUserAndRevokeTokensAsync(Guid userId, CancellationToken cancellationToken)
	{
		var user = await userManager.FindByIdAsync(userId.ToString());
		if (user is not null)
		{
			await userManager.SetLockoutEnabledAsync(user, true);
			await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
			await userManager.UpdateSecurityStampAsync(user);
		}

		var now = DateTime.UtcNow;
		var activeTokens = await db.RefreshTokens
			.Where(t => t.UserId == userId && t.RevokedAtUtc == null && t.ExpiresAtUtc > now)
			.ToListAsync(cancellationToken);

		foreach (var token in activeTokens)
		{
			token.RevokedAtUtc = now;
			token.RevokedReason = "AccountDeactivated";
		}
	}

	private async Task UnlockUserAsync(Guid userId, CancellationToken cancellationToken)
	{
		var user = await userManager.FindByIdAsync(userId.ToString());
		if (user is not null)
		{
			await userManager.SetLockoutEndDateAsync(user, null);
		}
	}
}
