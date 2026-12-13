using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Exercises;

public sealed class ActivateExerciseHandler(IExerciseRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<ActivateExerciseCommand, Result>
{
	public async Task<Result> Handle(ActivateExerciseCommand command, CancellationToken cancellationToken)
	{
		var exercise = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (exercise is null) return Result.Failure("Exercise.NotFound", "Exercise not found.");
		exercise.Reactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
