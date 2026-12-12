using TraininApp.Application.Common;
using TraininApp.Application.DTOs;

namespace TraininApp.Application.Interfaces;

public interface IIdentityService
{
	Task<Result> RegisterAsync(RegisterData data, CancellationToken cancellationToken = default);
	Task<Result<Guid>> ProvisionProfessionalAsync(ProfessionalRegistrationData data, CancellationToken cancellationToken = default);
	Task<Result<Guid>> ProvisionMemberAsync(MemberRegistrationData data, CancellationToken cancellationToken = default);
	Task<Result<AuthenticationResult>> LoginAsync(LoginData data, CancellationToken cancellationToken = default);
	Task<Result<AuthenticationResult>> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
	Task<Result<UserProfileData>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default);
	Task<Result> UpdateProfileAsync(Guid userId, ProfileUpdateData data, CancellationToken cancellationToken = default);
	Task<Result> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default, string? tokenId = null, DateTime? tokenExpiresAtUtc = null);
	Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default);
	Task<Result> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken = default);
	Task<Result> LogoutAsync(Guid? userId, string? refreshToken, string? tokenId, DateTime? tokenExpiresAtUtc, CancellationToken cancellationToken = default);
}
