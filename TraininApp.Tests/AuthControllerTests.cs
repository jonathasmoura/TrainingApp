using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using TraininApp.API.Controllers;
using TraininApp.API.Contracts;
using TraininApp.API.Options;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Interfaces;
using Xunit;

namespace TraininApp.Tests;

public sealed class AuthControllerTests
{
	private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
	private static readonly RefreshTokenCookieOptions CookieOptions = new();

	[Fact]
	public async Task Login_SetsSecureHttpOnlyRefreshCookie_AndDoesNotExposeRefreshToken()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.LoginAsync(It.IsAny<LoginData>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result<AuthenticationResult>.Success(CreateAuthenticationResult("login-refresh-token")));
		var controller = CreateController(identity.Object);

		var result = await controller.Login(new LoginRequest { UserName = "member", Password = "Password1!" }, CancellationToken.None);

		var response = Assert.IsType<OkObjectResult>(result);
		var body = Assert.IsType<AuthenticationResponse>(response.Value);
		Assert.DoesNotContain("login-refresh-token", System.Text.Json.JsonSerializer.Serialize(body));
		var cookie = controller.Response.Headers.SetCookie.ToString();
		Assert.Contains("refresh_token=login-refresh-token", cookie);
		Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("path=/api/v1/auth", cookie, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task Refresh_ReadsRefreshTokenFromCookie()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.RefreshAsync("cookie-refresh-token", It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result<AuthenticationResult>.Success(CreateAuthenticationResult("rotated-refresh-token")));
		var controller = CreateController(identity.Object);
		controller.Request.Headers.Cookie = "refresh_token=cookie-refresh-token";

		var result = await controller.Refresh(CancellationToken.None);

		Assert.IsType<OkObjectResult>(result);
		identity.Verify(x => x.RefreshAsync("cookie-refresh-token", It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task RefreshFailure_DeletesDeadRefreshCookie()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.RefreshAsync("dead-refresh-token", It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result<AuthenticationResult>.Failure("invalid_credentials", "Refresh token inválido ou expirado."));
		var controller = CreateController(identity.Object);
		controller.Request.Headers.Cookie = "refresh_token=dead-refresh-token";

		var result = await controller.Refresh(CancellationToken.None);

		var response = Assert.IsType<ObjectResult>(result);
		Assert.Equal(StatusCodes.Status401Unauthorized, response.StatusCode);
		Assert.Contains("refresh_token=;", controller.Response.Headers.SetCookie.ToString());
	}

	[Fact]
	public async Task Logout_RevokesCurrentSessionAndDeletesCookie()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.LogoutAsync(UserId, "session-refresh-token", "current-jti", It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result.Success());
		var controller = CreateController(identity.Object, includeIdentityClaim: true);
		controller.Request.Headers.Cookie = "refresh_token=session-refresh-token";
		controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
			new Claim(ClaimTypes.NameIdentifier, UserId.ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, "current-jti")
		], "Test"));

		var result = await controller.Logout(CancellationToken.None);

		Assert.IsType<NoContentResult>(result);
		identity.Verify(x => x.LogoutAsync(UserId, "session-refresh-token", "current-jti", It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Once);
		Assert.Contains("refresh_token=;", controller.Response.Headers.SetCookie.ToString());
	}

	[Fact]
	public async Task Logout_WithoutCookie_IsIdempotentAndDeletesCookie()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.LogoutAsync(UserId, null, null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result.Success());
		var controller = CreateController(identity.Object);

		var result = await controller.Logout(CancellationToken.None);

		Assert.IsType<NoContentResult>(result);
		identity.Verify(x => x.LogoutAsync(UserId, null, null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Once);
		Assert.Contains("refresh_token=;", controller.Response.Headers.SetCookie.ToString());
	}

	[Fact]
	public async Task Logout_WithMalformedIdentity_ReturnsUnauthorizedAndDeletesCookie()
	{
		var identity = new Mock<IIdentityService>();
		var controller = CreateController(identity.Object, includeIdentityClaim: false);
		controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
			new Claim(ClaimTypes.NameIdentifier, "not-a-guid")
		], "Test"));

		var result = await controller.Logout(CancellationToken.None);

		var response = Assert.IsType<ObjectResult>(result);
		Assert.Equal(StatusCodes.Status401Unauthorized, response.StatusCode);
		Assert.IsType<ProblemDetails>(response.Value);
		identity.Verify(x => x.LogoutAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);
		Assert.Contains("refresh_token=;", controller.Response.Headers.SetCookie.ToString());
	}

	[Fact]
	public async Task LoginFailure_ReturnsProblemDetails()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.LoginAsync(It.IsAny<LoginData>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result<AuthenticationResult>.Failure("invalid_credentials", "Usuário ou senha inválidos."));
		var controller = CreateController(identity.Object);

		var result = await controller.Login(new LoginRequest { UserName = "member", Password = "wrong" }, CancellationToken.None);

		var response = Assert.IsType<ObjectResult>(result);
		Assert.Equal(StatusCodes.Status401Unauthorized, response.StatusCode);
		var problem = Assert.IsType<ProblemDetails>(response.Value);
		Assert.Equal("Usuário ou senha inválidos.", problem.Detail);
	}

	[Fact]
	public void AuthenticationResponseDoesNotExposeRefreshToken()
	{
		var properties = typeof(AuthenticationResponse).GetProperties().Select(property => property.Name);

		Assert.DoesNotContain("RefreshToken", properties);
	}

	[Fact]
	public void RefreshDocumentsAuthenticationResponseAndProblemDetails()
	{
		var method = typeof(AuthController).GetMethod(nameof(AuthController.Refresh))!;
		var attributes = method.GetCustomAttributes<ProducesResponseTypeAttribute>();

		Assert.Contains(attributes, attribute => attribute.StatusCode == StatusCodes.Status200OK && attribute.Type == typeof(AuthenticationResponse));
		Assert.Contains(attributes, attribute => attribute.StatusCode == StatusCodes.Status401Unauthorized && attribute.Type == typeof(ProblemDetails));
	}

	private static AuthController CreateController(IIdentityService identityService, bool includeIdentityClaim = true)
	{
		var httpContext = new DefaultHttpContext();
		httpContext.User = includeIdentityClaim
			? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId.ToString())], "Test"))
			: new ClaimsPrincipal(new ClaimsIdentity());
		return new AuthController(identityService, Options.Create(CookieOptions))
		{
			ControllerContext = new ControllerContext { HttpContext = httpContext }
		};
	}

	private static AuthenticationResult CreateAuthenticationResult(string refreshToken) =>
		new("access-token", DateTime.UtcNow.AddMinutes(10), refreshToken, "member", ["Member"]);
}
