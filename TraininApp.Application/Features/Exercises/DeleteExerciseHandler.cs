using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Exercises;

public sealed class DeleteExerciseHandler(IExerciseRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<DeleteExerciseCommand, Result>
{
	public async Task<Result> Handle(DeleteExerciseCommand command, CancellationToken cancellationToken)
	{
		var exercise = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (exercise is null) return Result.Failure("Exercise.NotFound", "Exercise not found.");
		if (await repository.HasWorkoutItemsAsync(command.Id, cancellationToken)) return Result.Failure("Exercise.HasWorkoutItems", "The exercise cannot be deleted because it is linked to a workout plan.");
		exercise.Deactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
