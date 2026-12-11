using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using TraininApp.API.Contracts;
using TraininApp.API.Extensions;
using TraininApp.API.Options;
using TraininApp.Application.DTOs;
using TraininApp.Application.Interfaces;

namespace TraininApp.API.Controllers;

/// <summary>
/// Endpoints para cadastro, autenticação, renovação de tokens e encerramento de sessões de usuários.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
[ApiExplorerSettings(GroupName = "auth")]
public sealed class AuthController(IIdentityService identityService, IOptions<RefreshTokenCookieOptions> refreshTokenCookieOptions) : ControllerBase
{
	private const string RefreshTokenCookieName = "refresh_token";
	private readonly RefreshTokenCookieOptions _refreshTokenCookieOptions = refreshTokenCookieOptions.Value;
	/// <summary>
	/// Cria uma nova conta de usuário.
	/// </summary>
	/// <param name="request">Os dados de registro contendo os detalhes do usuário.</param>
	/// <param name="cancellationToken">O token de cancelamento.</param>
	/// <response code="201">Conta criada. Faça login para obter um token de acesso.</response>
	/// <response code="400">Se os dados de registro forem inválidos.</response>
	[HttpPost("register")]
	[EnableRateLimiting(RateLimitOptions.RegisterPolicy)]
	[ProducesResponseType(StatusCodes.Status201Created)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
	public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
	{
		var result = await identityService.RegisterAsync(new RegisterData(request.UserName, request.FirstName, request.LastName, request.Email, request.MobilePhone, request.AlternatePhone, request.Password, request.TaxId, request.BirthDate, request.GuardianName, request.GuardianTaxId), cancellationToken);
		return result.IsSuccess ? StatusCode(StatusCodes.Status201Created) : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	/// <summary>
	/// Valida as credenciais do usuário e retorna um token de acesso.
	/// </summary>
	/// <param name="request">A solicitação de login contendo as credenciais do usuário.</param>
	/// <param name="cancellationToken">O token de cancelamento.</param>
	/// <response code="200">Retorna o token de acesso e as informações do usuário.</response>
	/// <response code="401">Se as credenciais forem inválidas.</response>
	[HttpPost("login")]
	[EnableRateLimiting(RateLimitOptions.LoginPolicy)]
	[ProducesResponseType(typeof(AuthenticationResponse), StatusCodes.Status200OK)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
	public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
	{
		var result = await identityService.LoginAsync(new LoginData(request.UserName, request.Password), cancellationToken);
		if (!result.IsSuccess) return Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status401Unauthorized, title: result.Error?.Code);
		SetRefreshTokenCookie(result.Value!.RefreshToken);
		return Ok(ToResponse(result.Value));
	}

	/// <summary>
	/// Renova o token de acesso e substitui o refresh token utilizado.
	/// </summary>
	/// <param name="cancellationToken">O token de cancelamento.</param>
	/// <response code="200">Retorna um novo token de acesso e grava um novo refresh token em cookie HttpOnly.</response>
	/// <response code="401">Se o refresh token for inválido, expirado ou já utilizado.</response>
	[HttpPost("refresh")]
	[EnableRateLimiting(RateLimitOptions.RefreshPolicy)]
	[ProducesResponseType(typeof(AuthenticationResponse), StatusCodes.Status200OK)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
	public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
	{
		var result = await identityService.RefreshAsync(Request.Cookies[RefreshTokenCookieName] ?? string.Empty, cancellationToken);
		if (!result.IsSuccess)
		{
			DeleteRefreshTokenCookie();
			return Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status401Unauthorized, title: result.Error?.Code);
		}
		SetRefreshTokenCookie(result.Value!.RefreshToken);
		return Ok(ToResponse(result.Value));
	}

	/// <summary>
	/// Solicita o envio de um link para redefinição de senha para o e-mail do usuário.
	/// </summary>
	/// <param name="request">A solicitação de esqueci a senha contendo o e-mail do usuário.</param>
	/// <param name="cancellationToken">O token de cancelamento.</param>
	/// <response code="202">Solicitação de redefinição de senha aceita.</response>
	[HttpPost("forgot-password")]
	[EnableRateLimiting(RateLimitOptions.ForgotPasswordPolicy)]
	[ProducesResponseType(StatusCodes.Status202Accepted)]
	public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
	{
		await identityService.RequestPasswordResetAsync(request.Email, cancellationToken);
		return Accepted();
	}

	/// <summary>
	/// Redefine a senha do usuário para um novo valor.
	/// </summary>
	/// <param name="request">A solicitação de redefinição de senha contendo e-mail, token e nova senha.</param>
	/// <param name="cancellationToken">O token de cancelamento.</param>
	/// <response code="204">Indica que a senha foi redefinida com sucesso.</response>
	/// <response code="400">Se os dados de redefinição forem inválidos.</response>
	[HttpPost("reset-password")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
	public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
	{
		var result = await identityService.ResetPasswordAsync(request.Email, request.Token, request.NewPassword, cancellationToken);
		return result.IsSuccess ? NoContent() : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	/// <summary>
	/// Encerra a sessão e invalida o refresh token atual.
	/// </summary>
	/// <param name="cancellationToken">O token de cancelamento.</param>
	/// <response code="204">Indica que o usuário foi desconectado com sucesso.</response>
	[AllowAnonymous]
	[HttpPost("logout")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
	public async Task<IActionResult> Logout(CancellationToken cancellationToken)
	{
		var refreshToken = Request.Cookies[RefreshTokenCookieName];
		DeleteRefreshTokenCookie();
		var userId = User.TryGetUserId(out var authenticatedUserId) ? authenticatedUserId : (Guid?)null;

		var expiresAt = User.FindFirstValue(JwtRegisteredClaimNames.Exp) is { } exp && long.TryParse(exp, out var seconds)
			? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
			: (DateTime?)null;
		var result = await identityService.LogoutAsync(userId, refreshToken, User.FindFirstValue(JwtRegisteredClaimNames.Jti), expiresAt, cancellationToken);
		return result.IsSuccess ? NoContent() : Problem(detail: result.Error?.Message, statusCode: StatusCodes.Status400BadRequest, title: result.Error?.Code);
	}

	private void SetRefreshTokenCookie(string refreshToken)
	{
		Response.Cookies.Append(RefreshTokenCookieName, refreshToken, new CookieOptions
		{
			HttpOnly = true,
			Secure = _refreshTokenCookieOptions.Secure,
			SameSite = _refreshTokenCookieOptions.SameSite,
			Path = _refreshTokenCookieOptions.Path,
			Expires = DateTimeOffset.UtcNow.AddDays(_refreshTokenCookieOptions.ExpirationDays),
			IsEssential = true
		});
	}

	private void DeleteRefreshTokenCookie()
	{
		Response.Cookies.Delete(RefreshTokenCookieName, new CookieOptions
		{
			Secure = _refreshTokenCookieOptions.Secure,
			SameSite = _refreshTokenCookieOptions.SameSite,
			Path = _refreshTokenCookieOptions.Path
		});
	}

	private static AuthenticationResponse ToResponse(AuthenticationResult result) =>
		new(result.AccessToken, result.ExpiresAtUtc, result.UserName, result.Roles);
}
