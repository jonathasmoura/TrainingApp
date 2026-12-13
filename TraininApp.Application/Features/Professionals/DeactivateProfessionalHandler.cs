using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Professionals;

public sealed class DeactivateProfessionalHandler(IProfessionalRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<DeactivateProfessionalCommand, Result>
{
	public async Task<Result> Handle(DeactivateProfessionalCommand command, CancellationToken cancellationToken)
	{
		var professional = await repository.GetByIdAsync(command.Id, cancellationToken);
		if (professional is null) return Result.Failure("Professional.NotFound", "Professional not found.");
		professional.Deactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
