using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using System.Text.Json;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.API.HealthChecks
{
	public static class SanitizedHealthCheckResponseWriter
	{
		private static readonly JsonSerializerOptions SerializerOptions = new()
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			WriteIndented = false
		};

		public static async Task WriteAsync(HttpContext context, HealthReport report)
		{
			context.Response.ContentType = "application/json; charset=utf-8";
			context.Response.StatusCode = report.Status == HealthStatus.Unhealthy
				? StatusCodes.Status503ServiceUnavailable
				: StatusCodes.Status200OK;

			var payload = new
			{
				status = report.Status.ToString(),
				timestampUtc = DateTime.UtcNow,
				checks = report.Entries.Select(entry => new
				{
					name = entry.Key,
					status = entry.Value.Status.ToString(),
					description = entry.Value.Description,
					metrics = entry.Value.Data
						.Where(kv => kv.Value is int or long or double or decimal or bool)
						.ToDictionary(kv => kv.Key, kv => kv.Value)
				})
			};

			await context.Response.WriteAsJsonAsync(payload, SerializerOptions, context.RequestAborted);
		}
	}
}
