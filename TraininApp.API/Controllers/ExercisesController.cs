using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Metadata;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Exercises;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Features.Exercises;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.API.Controllers;

[ApiController]
[Route("api/v1/exercises")]
[ApiExplorerSettings(GroupName = "exercises")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class ExercisesController(IDispatcher dispatcher) : ControllerBase
{
	[HttpGet]
	[Authorize(Policy = AuthorizationPolicies.ProfessionalOrMember)]
	[EndpointSummary("Listar exercícios")]
	[EndpointDescription("Retorna a lista de exercícios cadastrados.")]
	public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool? active = null, [FromQuery] EMuscleGroup? muscleGroup = null, [FromQuery] EDifficultyLevel? difficulty = null, [FromQuery] string? search = null, CancellationToken cancellationToken = default)
	{
		var result = await dispatcher.Query(new ListExercisesQuery(page, pageSize, active, muscleGroup, difficulty, search), cancellationToken);
		return Ok(new PagedResponse<ExerciseResponse>(result.Items.Select(ToResponse).ToList(), result.Page, result.PageSize, result.TotalItems));
	}

	[HttpPost]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Criar exercício")]
	[EndpointDescription("Cadastra um novo exercício para uso nos treinos.")]
	public async Task<IActionResult> Create(CreateExerciseRequest request, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new CreateExerciseCommand(request.Name, request.PrimaryMuscleGroup, request.Equipment, request.Difficulty, request.VideoUrl), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : ExerciseError(result.Error!);
	}

	[HttpPut("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Atualizar exercício")]
	[EndpointDescription("Atualiza os dados de um exercício existente.")]
	public async Task<IActionResult> Update(Guid id, UpdateExerciseRequest request, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new UpdateExerciseCommand(id, request.Name, request.PrimaryMuscleGroup, request.Equipment, request.Difficulty, request.VideoUrl), cancellationToken);
		return result.IsSuccess ? Ok(ToResponse(result.Value!)) : ExerciseError(result.Error!);
	}

	[HttpPatch("{id:guid}/activate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new ActivateExerciseCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : ExerciseError(result.Error!);
	}

	[HttpPatch("{id:guid}/deactivate")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeactivateExerciseCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : ExerciseError(result.Error!);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthorizationPolicies.AdminOrProfessional)]
	[EndpointSummary("Excluir exercício")]
	[EndpointDescription("Exclui um exercício cadastrado.")]
	public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
	{
		var result = await dispatcher.Send(new DeleteExerciseCommand(id), cancellationToken);
		return result.IsSuccess ? NoContent() : ExerciseError(result.Error!);
	}

	private static ExerciseResponse ToResponse(TraininApp.Application.Dtos.ExerciseDto exercise) => new(exercise.Id, exercise.Name, exercise.PrimaryMuscleGroup, exercise.Equipment, exercise.Difficulty, exercise.VideoUrl, exercise.Active);

	private IActionResult ExerciseError(Error error) => error.Code switch
	{
		"Exercise.NotFound" => NotFound(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status404NotFound }),
		"Exercise.DuplicateName" or "Exercise.HasWorkoutItems" => Conflict(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status409Conflict }),
		_ => BadRequest(new ProblemDetails { Title = error.Code, Detail = error.Message, Status = StatusCodes.Status400BadRequest })
	};
}
