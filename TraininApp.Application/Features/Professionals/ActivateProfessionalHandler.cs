using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Professionals;

public sealed class ActivateProfessionalHandler(IProfessionalRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<ActivateProfessionalCommand, Result>
{
	public async Task<Result> Handle(ActivateProfessionalCommand command, CancellationToken cancellationToken)
	{
		var professional = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (professional is null) return Result.Failure("Professional.NotFound", "Professional not found.");
		professional.Reactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result.Success();
	}
}
