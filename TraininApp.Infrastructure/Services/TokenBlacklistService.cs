using Microsoft.Extensions.Caching.Distributed;
using TraininApp.Application.Interfaces;

namespace TraininApp.Infrastructure.Services;

public sealed class TokenBlacklistService(IDistributedCache cache) : ITokenBlacklistService
{
	public async Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken = default) => await cache.GetStringAsync($"revoked:{jti.Trim()}", cancellationToken) is not null;
	public Task RevokeAsync(string jti, TimeSpan duration, CancellationToken cancellationToken = default)
	{
		if (duration <= TimeSpan.Zero) return Task.CompletedTask;
		return cache.SetStringAsync($"revoked:{jti.Trim()}", "1", new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = duration }, cancellationToken);
	}
}

