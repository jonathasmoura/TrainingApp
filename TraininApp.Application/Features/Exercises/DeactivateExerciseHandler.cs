using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Exercises;

public sealed class DeactivateExerciseHandler(IExerciseRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<DeactivateExerciseCommand, Result>
{
	public async Task<Result> Handle(DeactivateExerciseCommand command, CancellationToken cancellationToken)
	{
		var exercise = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (exercise is null) return Result.Failure("Exercise.NotFound", "Exercise not found.");
		exercise.Deactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
