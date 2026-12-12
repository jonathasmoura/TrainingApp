using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Exercises;

public sealed class CreateExerciseHandler(IExerciseRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<CreateExerciseCommand, Result<ExerciseDto>>
{
	public async Task<Result<ExerciseDto>> Handle(CreateExerciseCommand command, CancellationToken cancellationToken)
	{
		var name = command.Name.Trim();
		if (await repository.ExistsByNameAsync(name, cancellationToken: cancellationToken)) return Result<ExerciseDto>.Failure("Exercise.DuplicateName", "An exercise with this name already exists.");
		var exercise = new Exercise(name, command.PrimaryMuscleGroup, command.Equipment.Trim(), command.Difficulty, NormalizeVideoUrl(command.VideoUrl));
		repository.Add(exercise);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result<ExerciseDto>.Success(ToDto(exercise));
	}

	internal static ExerciseDto ToDto(Exercise exercise) => new(exercise.Id, exercise.Name, exercise.PrimaryMuscleGroup.ToString(), exercise.Equipment, exercise.Difficulty.ToString(), exercise.VideoUrl, exercise.Active);
	internal static string? NormalizeVideoUrl(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
