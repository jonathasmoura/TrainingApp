using System.Reflection;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Moq;
using TraininApp.API.Controllers;
using TraininApp.API.Contracts.Users;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests;

public sealed class UsersControllerTests
{
	private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

	[Fact]
	public async Task GetProfile_ReturnsCurrentUserProfile()
	{
		var profile = new UserProfileData(UserId, "member", "member@example.com", "Ana", "Silva", "11999999999", null, new DateOnly(1990, 1, 1), "12345678901", null, null, false);
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.GetProfileAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<UserProfileData>.Success(profile));
		var controller = CreateController(identity.Object);

		var result = await controller.GetProfile(CancellationToken.None);

		var response = Assert.IsType<OkObjectResult>(result);
		Assert.Equal("Ana", Assert.IsType<UserProfileResponse>(response.Value).FirstName);
	}

	[Fact]
	public async Task UpdateProfile_UsesPatchAndReturnsNoContent()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.UpdateProfileAsync(UserId, It.IsAny<ProfileUpdateData>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
		var controller = CreateController(identity.Object);

		var result = await controller.UpdateProfile(new UpdateUserProfileRequest { FirstName = "Novo nome" }, CancellationToken.None);

		Assert.IsType<NoContentResult>(result);
		identity.Verify(x => x.UpdateProfileAsync(UserId, It.Is<ProfileUpdateData>(data => data.FirstName == "Novo nome" && data.LastName == null), It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ChangePassword_WithInvalidCurrentPassword_ReturnsBadRequest()
	{
		var identity = new Mock<IIdentityService>();
		identity.Setup(x => x.ChangePasswordAsync(UserId, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result.Failure("identity_error", "Senha atual inválida."));
		var controller = CreateController(identity.Object);

		var result = await controller.ChangePassword(new ChangeUserPasswordRequest { CurrentPassword = "wrong", NewPassword = "NewPassword1!", ConfirmPassword = "NewPassword1!" }, CancellationToken.None);

		var response = Assert.IsType<ObjectResult>(result);
		Assert.Equal(StatusCodes.Status400BadRequest, response.StatusCode);
		Assert.IsType<ProblemDetails>(response.Value);
	}

	[Fact]
	public void ControllerRequiresAuthorization()
	{
		var attribute = typeof(UsersController).GetCustomAttribute<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>();

		Assert.NotNull(attribute);
	}

	[Fact]
	public async Task ChangePassword_RevokesAllActiveRefreshTokens()
	{
		await using var provider = CreateIdentityProvider();
		var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
		var db = provider.GetRequiredService<AcademyDbContext>();
		var user = new ApplicationUser { Id = UserId, UserName = "member", Email = "member@example.com", FirstName = "Ana", LastName = "Silva", PhoneNumber = "11999999999" };
		Assert.True((await userManager.CreateAsync(user, "OldPassword1!")).Succeeded);
		db.RefreshTokens.AddRange(
			new RefreshToken { UserId = UserId, TokenHash = "active-token", CreatedAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.AddDays(1) },
			new RefreshToken { UserId = UserId, TokenHash = "expired-token", CreatedAtUtc = DateTime.UtcNow.AddDays(-2), ExpiresAtUtc = DateTime.UtcNow.AddDays(-1) });
		await db.SaveChangesAsync();

		var service = new IdentityService(userManager, null!, null!, db, null!, null!, null!, Options.Create(new JwtOptions()));
		var result = await service.ChangePasswordAsync(UserId, "OldPassword1!", "NewPassword1!", CancellationToken.None);

		Assert.True(result.IsSuccess);
		var activeToken = await db.RefreshTokens.SingleAsync(x => x.TokenHash == "active-token");
		Assert.NotNull(activeToken.RevokedAtUtc);
	}

	[Fact]
	public async Task Logout_RevokesOnlyTheRefreshTokenForTheCurrentSession()
	{
		await using var provider = CreateIdentityProvider();
		var db = provider.GetRequiredService<AcademyDbContext>();
		const string currentRefreshToken = "current-session-token";
		const string otherRefreshToken = "other-session-token";
		db.RefreshTokens.AddRange(
			new RefreshToken { UserId = UserId, TokenHash = Hash(currentRefreshToken), CreatedAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.AddDays(1) },
			new RefreshToken { UserId = UserId, TokenHash = Hash(otherRefreshToken), CreatedAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.AddDays(1) });
		await db.SaveChangesAsync();

		var service = new IdentityService(null!, null!, null!, db, null!, null!, null!, Options.Create(new JwtOptions()));
		var result = await service.LogoutAsync(UserId, currentRefreshToken, null, null, CancellationToken.None);

		Assert.True(result.IsSuccess);
		Assert.NotNull((await db.RefreshTokens.SingleAsync(x => x.TokenHash == Hash(currentRefreshToken))).RevokedAtUtc);
		Assert.Null((await db.RefreshTokens.SingleAsync(x => x.TokenHash == Hash(otherRefreshToken))).RevokedAtUtc);
	}

	private static UsersController CreateController(IIdentityService identityService)
	{
		var controller = new UsersController(identityService)
		{
			ControllerContext = new ControllerContext
			{
				HttpContext = new DefaultHttpContext
				{
					User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId.ToString())], "Test"))
				}
			}
		};
		return controller;
	}

	private static ServiceProvider CreateIdentityProvider()
	{
		var services = new ServiceCollection();
		services.AddLogging(builder => builder.AddProvider(NullLoggerProvider.Instance));
		services.AddDbContext<AcademyDbContext>(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
		services.AddIdentityCore<ApplicationUser>()
			.AddRoles<IdentityRole<Guid>>()
			.AddEntityFrameworkStores<AcademyDbContext>();
		return services.BuildServiceProvider();
	}

	private sealed class NullLoggerProvider : ILoggerProvider
	{
		public static NullLoggerProvider Instance { get; } = new();
		public ILogger CreateLogger(string categoryName) => NullLogger.Instance;
		public void Dispose() { }
	}

	private sealed class NullLogger : ILogger
	{
		public static NullLogger Instance { get; } = new();
		public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
		public bool IsEnabled(LogLevel logLevel) => false;
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }
	}

	private sealed class NullScope : IDisposable
	{
		public static NullScope Instance { get; } = new();
		public void Dispose() { }
	}

	private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
