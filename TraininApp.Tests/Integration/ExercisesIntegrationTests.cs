using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class ExercisesIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task CreateWithInvalidNameOrVideo_ReturnsBadRequest()
	{
		using var client = CreateAdminClient();
		using var emptyName = await client.PostAsync("/api/v1/exercises", Json("{\"name\":\"\",\"primaryMuscleGroup\":\"Chest\",\"equipment\":\"Bar\",\"difficulty\":\"Beginner\"}"));
		Assert.Equal(HttpStatusCode.BadRequest, emptyName.StatusCode);
		using var invalidVideo = await CreateAdminClient().PostAsync("/api/v1/exercises", Json("{\"name\":\"Invalid Video\",\"primaryMuscleGroup\":\"Chest\",\"equipment\":\"Bar\",\"difficulty\":\"Beginner\",\"videoUrl\":\"not-a-url\"}"));
		Assert.Equal(HttpStatusCode.BadRequest, invalidVideo.StatusCode);
	}

	[Fact]
	public async Task DuplicateName_ReturnsConflict()
	{
		var name = $"Duplicate Exercise {Guid.NewGuid():N}";
		using var first = CreateAdminClient();
		using var second = CreateAdminClient();
		Assert.Equal(HttpStatusCode.OK, (await first.PostAsync("/api/v1/exercises", Json($"{{\"name\":\"{name}\",\"primaryMuscleGroup\":1,\"equipment\":\"Bar\",\"difficulty\":1}}"))).StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, (await second.PostAsync("/api/v1/exercises", Json($"{{\"name\":\" {name.ToLowerInvariant()} \",\"primaryMuscleGroup\":1,\"equipment\":\"Bar\",\"difficulty\":1}}"))).StatusCode);
	}

	[Fact]
	public async Task LinkedExerciseCannotBeDeleted()
	{
		var exercise = new Exercise($"Linked Exercise {Guid.NewGuid():N}", EMuscleGroup.Legs, "Machine", EDifficultyLevel.Beginner);
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Exercises.Add(exercise);
			db.WorkoutItems.Add(new WorkoutItem(Guid.NewGuid(), exercise.Id, "A", 3, 10, 60));
			await db.SaveChangesAsync();
		}
		using var response = await CreateAdminClient().DeleteAsync($"/api/v1/exercises/{exercise.Id}");
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task ExerciseLifecycleAndFilteredList_Works()
	{
		var name = $"Lifecycle Exercise {Guid.NewGuid():N}";
		using var createClient = CreateAdminClient();
		using var create = await createClient.PostAsync("/api/v1/exercises", Json($"{{\"name\":\"{name}\",\"primaryMuscleGroup\":5,\"equipment\":\"Cable\",\"difficulty\":2,\"videoUrl\":\"https://example.com/video\"}}"));
		Assert.Equal(HttpStatusCode.OK, create.StatusCode);
		var id = System.Text.Json.JsonDocument.Parse(await create.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
		Assert.Equal(HttpStatusCode.NoContent, (await CreateAdminClient().PatchAsync($"/api/v1/exercises/{id}/deactivate", null)).StatusCode);
		Assert.Equal(HttpStatusCode.OK, (await CreateAdminClient().GetAsync($"/api/v1/exercises?active=false&muscleGroup=5&difficulty=2&search={Uri.EscapeDataString(name)}&page=1&pageSize=20")).StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, (await CreateAdminClient().PatchAsync($"/api/v1/exercises/{id}/activate", null)).StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, (await CreateAdminClient().DeleteAsync($"/api/v1/exercises/{id}")).StatusCode);
	}

	private HttpClient CreateAdminClient()
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
		return client;
	}

	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");

	private static string CreateToken()
	{
		var claims = new[] { new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()), new Claim("role", "Admin") };
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("TraininApp.API", "TraininApp.Client", claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
	}
}
