using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Users;
using TraininApp.API.Extensions;
using TraininApp.Application.DTOs;
using TraininApp.Application.Interfaces;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/users")]
[ApiExplorerSettings(GroupName = "users")]
[Authorize]
public sealed class UsersController(IIdentityService identityService) : ControllerBase
{
	/// <summary>
	/// Retorna o perfil do usuário autenticado.
	/// </summary>
	[HttpGet("me")]
	[ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
	public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
	{
		if (!User.TryGetUserId(out var userId)) return Unauthorized();
		var result = await identityService.GetProfileAsync(userId, cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status404NotFound, title: result.Error?.Code);
	}

	[HttpPatch("me")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
	public async Task<IActionResult> UpdateProfile(UpdateUserProfileRequest request, CancellationToken cancellationToken)
	{
		if (!User.TryGetUserId(out var userId)) return Unauthorized();
		var result = await identityService.UpdateProfileAsync(
			userId,
			new ProfileUpdateData(request.FirstName, request.LastName, request.MobilePhone, request.AlternatePhone, request.BirthDate, request.GuardianName, request.GuardianTaxId),
			cancellationToken);
		return result.IsSuccess ? NoContent() : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	/// <summary>
	/// Altera a senha do usuário autenticado.
	/// </summary>
	[HttpPatch("me/password")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
	public async Task<IActionResult> ChangePassword(ChangeUserPasswordRequest request, CancellationToken cancellationToken)
	{
		if (!User.TryGetUserId(out var userId)) return Unauthorized();
		var expiresAt = User.FindFirstValue(JwtRegisteredClaimNames.Exp) is { } exp && long.TryParse(exp, out var seconds)
			? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
			: (DateTime?)null;
		var result = await identityService.ChangePasswordAsync(
			userId,
			request.CurrentPassword,
			request.NewPassword,
			cancellationToken,
			User.FindFirstValue(JwtRegisteredClaimNames.Jti),
			expiresAt);
		return result.IsSuccess ? NoContent() : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	private static UserProfileResponse ToResponse(UserProfileData profile) =>
		new(profile.Id, profile.UserName, profile.Email, profile.FirstName, profile.LastName, profile.MobilePhone, profile.AlternatePhone, profile.BirthDate, profile.TaxId, profile.GuardianName, profile.GuardianTaxId, profile.ParQSigned);
}