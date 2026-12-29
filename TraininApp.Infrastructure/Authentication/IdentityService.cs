using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Authentication;

public sealed class IdentityService(
	UserManager<ApplicationUser> userManager,
	SignInManager<ApplicationUser> signInManager,
	RoleManager<IdentityRole<Guid>> roleManager,
	AcademyDbContext db,
	ITokenService tokenService,
	ITokenBlacklistService tokenBlacklist,
	IPasswordResetEmailSender passwordResetEmailSender,
	IOptions<JwtOptions> jwtOptions) : IIdentityService
{
	private const string MemberRole = "Member";
	private const string ProfessionalRole = "Professional";
	private readonly JwtOptions _jwtOptions = jwtOptions.Value;

	public async Task<Result> RegisterAsync(RegisterData data, CancellationToken cancellationToken = default)
	{
		var validation = ValidateRequired(
			(nameof(data.UserName), data.UserName),
			(nameof(data.FirstName), data.FirstName),
			(nameof(data.LastName), data.LastName),
			(nameof(data.Email), data.Email),
			(nameof(data.MobilePhone), data.MobilePhone),
			(nameof(data.Password), data.Password),
			(nameof(data.TaxId), data.TaxId));
		if (validation is not null) return validation;
		cancellationToken.ThrowIfCancellationRequested();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
		var user = new ApplicationUser
		{
			UserName = data.UserName.Trim(),
			Email = data.Email.Trim(),
			PhoneNumber = data.MobilePhone.Trim(),
			FirstName = data.FirstName.Trim(),
			LastName = data.LastName.Trim(),
			AlternatePhone = data.AlternatePhone?.Trim()
		};

		cancellationToken.ThrowIfCancellationRequested();
		var createResult = await userManager.CreateAsync(user, data.Password);
		cancellationToken.ThrowIfCancellationRequested();
		if (!createResult.Succeeded) return Failure(createResult);

		cancellationToken.ThrowIfCancellationRequested();
		var roleExists = await roleManager.RoleExistsAsync(MemberRole);
		cancellationToken.ThrowIfCancellationRequested();
		if (!roleExists)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var roleResult = await roleManager.CreateAsync(new IdentityRole<Guid>(MemberRole));
			cancellationToken.ThrowIfCancellationRequested();
			if (!roleResult.Succeeded) return Failure(roleResult);
		}

		var member = new Member(user.Id, $"{data.FirstName.Trim()} {data.LastName.Trim()}", data.TaxId.Trim(), data.BirthDate, data.GuardianName?.Trim(), data.GuardianTaxId?.Trim());
		db.Members.Add(member);
		cancellationToken.ThrowIfCancellationRequested();
		var roleAssignment = await userManager.AddToRoleAsync(user, MemberRole);
		cancellationToken.ThrowIfCancellationRequested();
		if (!roleAssignment.Succeeded) return Failure(roleAssignment);

		await db.SaveChangesAsync(cancellationToken);
		await transaction.CommitAsync(cancellationToken);
		return Result.Success();
	}

	public async Task<Result<Guid>> ProvisionProfessionalAsync(ProfessionalRegistrationData data, CancellationToken cancellationToken = default)
	{
		var validation = ValidateRequired(
			(nameof(data.UserName), data.UserName),
			(nameof(data.Email), data.Email),
			(nameof(data.MobilePhone), data.MobilePhone),
			(nameof(data.Password), data.Password),
			(nameof(data.Name), data.Name),
			(nameof(data.TaxId), data.TaxId),
			(nameof(data.LicenseNumber), data.LicenseNumber),
			(nameof(data.Specialty), data.Specialty));
		if (validation is not null) return Result<Guid>.Failure(validation.Error!.Code, validation.Error.Message);

		var nameParts = data.Name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		var firstName = nameParts[0];
		var lastName = nameParts.Length > 1 ? nameParts[1] : nameParts[0];
		await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
		var user = new ApplicationUser
		{
			UserName = data.UserName.Trim(),
			Email = data.Email.Trim(),
			PhoneNumber = data.MobilePhone.Trim(),
			FirstName = firstName,
			LastName = lastName
		};
		var createResult = await userManager.CreateAsync(user, data.Password);
		if (!createResult.Succeeded) return Result<Guid>.Failure("Identity.Invalid", string.Join(" ", createResult.Errors.Select(x => x.Description)));
		var roleResult = await EnsureRoleAsync(ProfessionalRole, cancellationToken);
		if (!roleResult.IsSuccess) return Result<Guid>.Failure(roleResult.Error!.Code, roleResult.Error.Message);
		var professional = new Professional(user.Id, data.Name.Trim(), data.TaxId.Trim(), data.LicenseNumber.Trim(), data.LicenseExpirationDate, data.Specialty.Trim());
		db.Professionals.Add(professional);
		var assignment = await userManager.AddToRoleAsync(user, ProfessionalRole);
		if (!assignment.Succeeded) return Result<Guid>.Failure("Identity.Invalid", string.Join(" ", assignment.Errors.Select(x => x.Description)));
		await db.SaveChangesAsync(cancellationToken);
		if (transaction is not null) await transaction.CommitAsync(cancellationToken);
		return Result<Guid>.Success(professional.Id);
	}

	public async Task<Result<Guid>> ProvisionMemberAsync(MemberRegistrationData data, CancellationToken cancellationToken = default)
	{
		var validation = ValidateRequired(
			(nameof(data.UserName), data.UserName),
			(nameof(data.Email), data.Email),
			(nameof(data.MobilePhone), data.MobilePhone),
			(nameof(data.Password), data.Password),
			(nameof(data.Name), data.Name),
			(nameof(data.TaxId), data.TaxId));
		if (validation is not null) return Result<Guid>.Failure(validation.Error!.Code, validation.Error.Message);

		var nameParts = data.Name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		var firstName = nameParts[0];
		var lastName = nameParts.Length > 1 ? nameParts[1] : nameParts[0];
		await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
			? await db.Database.BeginTransactionAsync(cancellationToken)
			: null;
		var user = new ApplicationUser
		{
			UserName = data.UserName.Trim(),
			Email = data.Email.Trim(),
			PhoneNumber = data.MobilePhone.Trim(),
			FirstName = firstName,
			LastName = lastName
		};

		var createResult = await userManager.CreateAsync(user, data.Password);
		if (!createResult.Succeeded) return Result<Guid>.Failure("Identity.Invalid", string.Join(" ", createResult.Errors.Select(x => x.Description)));
		var roleResult = await EnsureRoleAsync(MemberRole, cancellationToken);

		if (!roleResult.IsSuccess) return Result<Guid>.Failure(roleResult.Error!.Code, roleResult.Error.Message);
		var member = new Member(
			user.Id,
			data.Name.Trim(),
			data.TaxId.Trim(),
			data.BirthDate,
			data.GuardianName?.Trim(),
			data.GuardianTaxId?.Trim(),
			homeUnitId: data.HomeUnitId);
			db.Members.Add(member);

		var assignment = await userManager.AddToRoleAsync(user, MemberRole);
		if (!assignment.Succeeded) return Result<Guid>.Failure("Identity.Invalid", string.Join(" ", assignment.Errors.Select(x => x.Description)));
		await db.SaveChangesAsync(cancellationToken);
		if (transaction is not null) await transaction.CommitAsync(cancellationToken);
		return Result<Guid>.Success(member.Id);
	}

	private async Task<Result> EnsureRoleAsync(string role, CancellationToken cancellationToken)
	{
		if (await roleManager.RoleExistsAsync(role)) return Result.Success();
		var result = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
		return result.Succeeded ? Result.Success() : Result.Failure("Identity.Invalid", string.Join(" ", result.Errors.Select(x => x.Description)));
	}

	public async Task<Result<AuthenticationResult>> LoginAsync(LoginData data, CancellationToken cancellationToken = default)
	{
		var validation = ValidateRequired(
			(nameof(data.UserName), data.UserName),
			(nameof(data.Password), data.Password));
		if (validation is not null) return Result<AuthenticationResult>.Failure(validation.Error!.Code, validation.Error.Message);
		cancellationToken.ThrowIfCancellationRequested();
		var user = await userManager.FindByNameAsync(data.UserName.Trim());
		cancellationToken.ThrowIfCancellationRequested();
		if (user is null)
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Usuário ou senha inválidos.");
		var signInResult = await signInManager.CheckPasswordSignInAsync(user, data.Password, lockoutOnFailure: true);
		cancellationToken.ThrowIfCancellationRequested();
		if (!signInResult.Succeeded) return Result<AuthenticationResult>.Failure("invalid_credentials", "Usuário ou senha inválidos.");

		var roles = await userManager.GetRolesAsync(user);
		cancellationToken.ThrowIfCancellationRequested();
		return Result<AuthenticationResult>.Success(await CreateAuthenticationResultAsync(user, roles, cancellationToken));
	}

	public async Task<Result<AuthenticationResult>> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(refreshToken))
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado.");

		cancellationToken.ThrowIfCancellationRequested();
		var tokenHash = HashRefreshToken(refreshToken);
		var storedToken = await db.RefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);
		if (storedToken is null)
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado.");

		var now = DateTime.UtcNow;
		if (storedToken.RevokedAtUtc is not null)
		{
			await RevokeAllUserRefreshTokensAsync(storedToken.UserId, now, RefreshTokenRevocationReasons.ReuseDetected, cancellationToken);
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado.");
		}

		if (storedToken.ExpiresAtUtc <= now)
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado.");

		var user = await userManager.FindByIdAsync(storedToken.UserId.ToString());
		cancellationToken.ThrowIfCancellationRequested();
		if (user is null)
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado.");

		var roles = await userManager.GetRolesAsync(user);
		cancellationToken.ThrowIfCancellationRequested();
		storedToken.RevokedAtUtc = DateTime.UtcNow;
		storedToken.RevokedReason = RefreshTokenRevocationReasons.Rotated;
		var nextRefreshToken = CreateRefreshToken(user.Id);
		db.RefreshTokens.Add(nextRefreshToken.Entity);

		try
		{
			await db.SaveChangesAsync(cancellationToken);
		}
		catch (DbUpdateConcurrencyException)
		{
			return Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado.");
		}

		return Result<AuthenticationResult>.Success(CreateAuthenticationResult(user, roles, nextRefreshToken.PlainText));
	}

	public async Task<Result<UserProfileData>> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var user = await userManager.FindByIdAsync(userId.ToString());
		var member = await db.Members.SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
		if (user is null || member is null) return Result<UserProfileData>.Failure("not_found", "Perfil não encontrado.");

		return Result<UserProfileData>.Success(new UserProfileData(
			user.Id,
			user.UserName ?? string.Empty,
			user.Email ?? string.Empty,
			user.FirstName,
			user.LastName,
			user.PhoneNumber ?? string.Empty,
			user.AlternatePhone,
			member.BirthDate,
			member.TaxId,
			member.GuardianName,
			member.GuardianTaxId,
			member.ParQSigned));
	}

	public async Task<Result> UpdateProfileAsync(Guid userId, ProfileUpdateData data, CancellationToken cancellationToken = default)
	{
		if (data.FirstName is null && data.LastName is null && data.MobilePhone is null && data.AlternatePhone is null && data.BirthDate is null && data.GuardianName is null && data.GuardianTaxId is null)
			return Result.Failure("validation_error", "Informe ao menos um campo para atualização.");
		var validation = ValidateProvided(
			(nameof(data.FirstName), data.FirstName),
			(nameof(data.LastName), data.LastName),
			(nameof(data.MobilePhone), data.MobilePhone));
		if (validation is not null) return validation;
		cancellationToken.ThrowIfCancellationRequested();
		var user = await userManager.FindByIdAsync(userId.ToString());
		cancellationToken.ThrowIfCancellationRequested();
		var member = await db.Members.SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
		if (user is null || member is null) return Result.Failure("not_found", "Perfil não encontrado.");

		await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
		if (data.FirstName is not null) user.FirstName = data.FirstName.Trim();
		if (data.LastName is not null) user.LastName = data.LastName.Trim();
		if (data.MobilePhone is not null) user.PhoneNumber = data.MobilePhone.Trim();
		if (data.AlternatePhone is not null) user.AlternatePhone = data.AlternatePhone.Trim();
		cancellationToken.ThrowIfCancellationRequested();
		var identityResult = await userManager.UpdateAsync(user);
		cancellationToken.ThrowIfCancellationRequested();
		if (!identityResult.Succeeded) return Failure(identityResult);

		var fullName = $"{user.FirstName} {user.LastName}".Trim();
		member.Update(
			fullName,
			data.BirthDate ?? member.BirthDate,
			data.GuardianName is null ? member.GuardianName : data.GuardianName.Trim(),
			data.GuardianTaxId is null ? member.GuardianTaxId : new string(data.GuardianTaxId.Where(char.IsDigit).ToArray()),
			member.ParQSigned,
			DateTime.UtcNow);

		await db.SaveChangesAsync(cancellationToken);
		await transaction.CommitAsync(cancellationToken);
		return Result.Success();
	}

	public async Task<Result> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default, string? tokenId = null, DateTime? tokenExpiresAtUtc = null)
	{
		var validation = ValidateRequired((nameof(currentPassword), currentPassword), (nameof(newPassword), newPassword));
		if (validation is not null) return validation;
		cancellationToken.ThrowIfCancellationRequested();
		var user = await userManager.FindByIdAsync(userId.ToString());
		cancellationToken.ThrowIfCancellationRequested();
		if (user is null) return Result.Failure("not_found", "Usuário não encontrado.");
		var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
		cancellationToken.ThrowIfCancellationRequested();
		if (!result.Succeeded) return Failure(result);

		var now = DateTime.UtcNow;
		var securityStampResult = await userManager.UpdateSecurityStampAsync(user);
		cancellationToken.ThrowIfCancellationRequested();
		if (!securityStampResult.Succeeded) return Failure(securityStampResult);

		await RevokeAllUserRefreshTokensAsync(userId, now, RefreshTokenRevocationReasons.PasswordChanged, cancellationToken);
		if (!string.IsNullOrWhiteSpace(tokenId) && tokenExpiresAtUtc is not null)
		{
			var duration = tokenExpiresAtUtc.Value - now;
			if (duration > TimeSpan.Zero) await tokenBlacklist.RevokeAsync(tokenId, duration, cancellationToken);
		}
		return Result.Success();
	}

	public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (string.IsNullOrWhiteSpace(email)) return;
		var user = await userManager.FindByEmailAsync(email.Trim());
		cancellationToken.ThrowIfCancellationRequested();
		if (user is null) return;
		var token = await userManager.GeneratePasswordResetTokenAsync(user);
		cancellationToken.ThrowIfCancellationRequested();
		await passwordResetEmailSender.SendAsync(user.Email!, token, cancellationToken);
	}

	public async Task<Result> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken = default)
	{
		var validation = ValidateRequired((nameof(email), email), (nameof(token), token), (nameof(newPassword), newPassword));
		if (validation is not null) return validation;
		cancellationToken.ThrowIfCancellationRequested();
		var user = await userManager.FindByEmailAsync(email.Trim());
		cancellationToken.ThrowIfCancellationRequested();
		if (user is null) return Result.Failure("invalid_token", "Token de recuperação inválido ou expirado.");
		var result = await userManager.ResetPasswordAsync(user, token, newPassword);
		cancellationToken.ThrowIfCancellationRequested();
		if (!result.Succeeded) return Failure(result, "invalid_token");

		var securityStampResult = await userManager.UpdateSecurityStampAsync(user);
		cancellationToken.ThrowIfCancellationRequested();
		if (!securityStampResult.Succeeded) return Failure(securityStampResult);

		await RevokeAllUserRefreshTokensAsync(user.Id, DateTime.UtcNow, RefreshTokenRevocationReasons.PasswordChanged, cancellationToken);
		return Result.Success();
	}

	private async Task<int> RevokeAllUserRefreshTokensAsync(Guid userId, DateTime now, string reason, CancellationToken cancellationToken)
	{
		var query = db.RefreshTokens
			.Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > now);

		if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
		{
			var tokens = await query.ToListAsync(cancellationToken);
			foreach (var token in tokens)
			{
				token.RevokedAtUtc = now;
				token.RevokedReason = reason;
			}
			await db.SaveChangesAsync(cancellationToken);
			return tokens.Count;
		}

		return await query.ExecuteUpdateAsync(setters => setters
			.SetProperty(token => token.RevokedAtUtc, now)
			.SetProperty(token => token.RevokedReason, reason), cancellationToken);
	}

	private static Result? ValidateRequired(params (string Name, string? Value)[] values)
	{
		var missing = values.Where(value => string.IsNullOrWhiteSpace(value.Value)).Select(value => value.Name).ToArray();
		return missing.Length == 0 ? null : Result.Failure("validation_error", $"Campos obrigatórios ausentes ou vazios: {string.Join(", ", missing)}.");
	}

	private static Result? ValidateProvided(params (string Name, string? Value)[] values)
	{
		var invalid = values.Where(value => value.Value is not null && string.IsNullOrWhiteSpace(value.Value)).Select(value => value.Name).ToArray();
		return invalid.Length == 0 ? null : Result.Failure("validation_error", $"Campos informados não podem estar vazios: {string.Join(", ", invalid)}.");
	}

	public async Task<Result> LogoutAsync(Guid? userId, string? refreshToken, string? tokenId, DateTime? tokenExpiresAtUtc, CancellationToken cancellationToken = default)
	{
		if (!string.IsNullOrWhiteSpace(refreshToken))
		{
			var tokenHash = HashRefreshToken(refreshToken);
			var storedToken = await db.RefreshTokens.SingleOrDefaultAsync(
				x => x.TokenHash == tokenHash && (userId == null || x.UserId == userId.Value),
				cancellationToken);
			if (storedToken is not null && storedToken.RevokedAtUtc is null)
			{
				storedToken.RevokedAtUtc = DateTime.UtcNow;
				storedToken.RevokedReason = RefreshTokenRevocationReasons.Logout;
				await db.SaveChangesAsync(cancellationToken);
			}
		}

		if (!string.IsNullOrWhiteSpace(tokenId) && tokenExpiresAtUtc is not null)
		{
			var duration = tokenExpiresAtUtc.Value - DateTime.UtcNow;
			if (duration > TimeSpan.Zero) await tokenBlacklist.RevokeAsync(tokenId, duration, cancellationToken);
		}
		return Result.Success();
	}

	private async Task<AuthenticationResult> CreateAuthenticationResultAsync(ApplicationUser user, IEnumerable<string> roles, CancellationToken cancellationToken)
	{
		var refreshToken = CreateRefreshToken(user.Id);
		db.RefreshTokens.Add(refreshToken.Entity);
		await db.SaveChangesAsync(cancellationToken);
		return CreateAuthenticationResult(user, roles, refreshToken.PlainText);
	}

	private AuthenticationResult CreateAuthenticationResult(ApplicationUser user, IEnumerable<string> roles, string refreshToken)
	{
		var roleList = roles.ToArray();
		var token = tokenService.GenerateToken(new TokenSubject(user.Id, user.UserName!, user.Email!, roleList));
		return new AuthenticationResult(token.AccessToken, token.ExpiresAtUtc, refreshToken, user.UserName!, roleList);
	}

	private RefreshTokenData CreateRefreshToken(Guid userId)
	{
		var plainText = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
			.Replace('+', '-')
			.Replace('/', '_')
			.TrimEnd('=');
		return new RefreshTokenData(plainText, new RefreshToken
		{
			UserId = userId,
			TokenHash = HashRefreshToken(plainText),
			CreatedAtUtc = DateTime.UtcNow,
			ExpiresAtUtc = DateTime.UtcNow.AddDays(_jwtOptions.RefreshTokenExpirationDays)
		});
	}

	private static string HashRefreshToken(string refreshToken) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(refreshToken)));

	private sealed record RefreshTokenData(string PlainText, RefreshToken Entity);

	private static Result Failure(IdentityResult result, string code = "identity_error") => Result.Failure(code, string.Join(" ", result.Errors.Select(error => error.Description)));
	private static Result<T> Failure<T>(IdentityResult result, string code = "identity_error") => Result<T>.Failure(code, string.Join(" ", result.Errors.Select(error => error.Description)));
}
