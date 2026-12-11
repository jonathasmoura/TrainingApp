using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using TraininApp.API.Controllers;
using TraininApp.API.Options;
using TraininApp.API.Swagger;
using Xunit;

namespace TraininApp.Tests;

public sealed class CorsAndSwaggerTests
{
	[Fact]
	public void CorsOptions_DefaultsToReactDevelopmentOrigin()
	{
		var options = new CorsOptions();

		Assert.Contains("http://localhost:5173", options.AllowedOrigins);
	}

	[Fact]
	public void AuthorizeOperationFilter_AddsBearerRequirementToControllerAuthorizedEndpoint()
	{
		var operation = new OpenApiOperation();
		var method = typeof(UsersController).GetMethod(nameof(UsersController.GetProfile))!;
		var context = CreateContext(method);

		new AuthorizeOperationFilter().Apply(operation, context);

		Assert.NotNull(operation.Security);
		Assert.Single(operation.Security!);
	}

	[Fact]
	public void AuthorizeOperationFilter_DoesNotAddBearerRequirementToPublicEndpoint()
	{
		var operation = new OpenApiOperation();
		var method = typeof(AuthController).GetMethod(nameof(AuthController.Login))!;
		var context = CreateContext(method);

		new AuthorizeOperationFilter().Apply(operation, context);

		Assert.True(operation.Security is null || operation.Security.Count == 0);
	}

	private static OperationFilterContext CreateContext(MethodInfo method) =>
		new(new ApiDescription(), null!, new SchemaRepository(), new OpenApiDocument(), method);
}
