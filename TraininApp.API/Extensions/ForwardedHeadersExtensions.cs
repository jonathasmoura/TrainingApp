using Microsoft.AspNetCore.HttpOverrides;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace TraininApp.API.Extensions;

public static class ForwardedHeadersExtensions
{
	public static IServiceCollection AddReverseProxyForwardedHeaders(this IServiceCollection services)
	{
		services.Configure<ForwardedHeadersOptions>(options =>
		{
			options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
			options.ForwardLimit = 2;
			options.KnownIPNetworks.Clear();
			options.KnownProxies.Clear();
		});

		return services;
	}
}
