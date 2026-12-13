using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Exercises;

public sealed class UpdateExerciseHandler(IExerciseRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<UpdateExerciseCommand, Result<ExerciseDto>>
{
	public async Task<Result<ExerciseDto>> Handle(UpdateExerciseCommand command, CancellationToken cancellationToken)
	{
		var exercise = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (exercise is null) return Result<ExerciseDto>.Failure("Exercise.NotFound", "Exercise not found.");
		var name = command.Name.Trim();
		if (await repository.ExistsByNameAsync(name, command.Id, cancellationToken)) return Result<ExerciseDto>.Failure("Exercise.DuplicateName", "An exercise with this name already exists.");
		exercise.Update(name, command.PrimaryMuscleGroup, command.Equipment.Trim(), command.Difficulty, CreateExerciseHandler.NormalizeVideoUrl(command.VideoUrl));
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result<ExerciseDto>.Success(CreateExerciseHandler.ToDto(exercise));
	}
}
