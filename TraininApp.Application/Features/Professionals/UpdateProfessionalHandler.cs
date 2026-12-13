using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Professionals;

public sealed class UpdateProfessionalHandler(IProfessionalRepository repository, IUnitOfWork unitOfWork) : ICommandHandler<UpdateProfessionalCommand, Result<ProfessionalDto>>
{
	public async Task<Result<ProfessionalDto>> Handle(UpdateProfessionalCommand command, CancellationToken cancellationToken)
	{
		var professional = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (professional is null) return Result<ProfessionalDto>.Failure("Professional.NotFound", "Professional not found.");
		professional.Update(command.Name.Trim(), command.LicenseExpirationDate, command.Status, command.Specialty.Trim());
		if (command.Status == EProfessionalStatus.Active) professional.Reactivate(); 
		else professional.Deactivate();
		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result<ProfessionalDto>.Success(CreateProfessionalHandler.ToDto(professional));
	}
}
