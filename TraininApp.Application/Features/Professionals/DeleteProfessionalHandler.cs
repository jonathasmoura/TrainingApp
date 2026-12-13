using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Professionals;

public sealed class DeleteProfessionalHandler(IProfessionalRepository repository, ISoftDeleteCascadeService cascadeService, IUnitOfWork unitOfWork) : ICommandHandler<DeleteProfessionalCommand, Result>
{
	public async Task<Result> Handle(DeleteProfessionalCommand command, CancellationToken cancellationToken)
	{
		var professional = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (professional is null) return Result.Failure("Professional.NotFound", "Professional not found.");
		if (await repository.HasActiveWorkoutPlansAsync(command.Id, cancellationToken)) return Result.Failure("Professional.HasActiveWorkoutPlans", "The professional cannot be deleted because they have active workout plans.");
		await cascadeService.CascadeProfessionalDeactivationAsync(professional, cancellationToken);
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
