using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Professionals;

public sealed class CreateProfessionalHandler(IProfessionalRepository repository, IIdentityService identityService) : ICommandHandler<CreateProfessionalCommand, Result<ProfessionalDto>>
{
	public async Task<Result<ProfessionalDto>> Handle(CreateProfessionalCommand command, CancellationToken cancellationToken)
	{
		var taxId = NormalizeTaxId(command.TaxId);
		var licenseNumber = command.LicenseNumber.Trim();
		if (await repository.ExistsByTaxIdAsync(taxId, cancellationToken: cancellationToken)) return Result<ProfessionalDto>.Failure("Professional.DuplicateTaxId", "A professional with this TaxId already exists.");
		if (await repository.ExistsByLicenseNumberAsync(licenseNumber, cancellationToken: cancellationToken)) return Result<ProfessionalDto>.Failure("Professional.DuplicateLicenseNumber", "A professional with this license number already exists.");
		var provisioned = await identityService.ProvisionProfessionalAsync(new ProfessionalRegistrationData(command.UserName, command.Email, command.MobilePhone, command.Password, command.Name, taxId, licenseNumber, command.LicenseExpirationDate, command.Specialty), cancellationToken);
		if (!provisioned.IsSuccess) return Result<ProfessionalDto>.Failure(provisioned.Error!.Code, provisioned.Error.Message);
		var professional = await repository.GetByIdAsync(provisioned.Value, cancellationToken);
		return professional is null ? Result<ProfessionalDto>.Failure("Professional.NotFound", "Professional not found.") : Result<ProfessionalDto>.Success(ToDto(professional));
	}

	internal static string NormalizeTaxId(string value) => new(value.Where(char.IsDigit).ToArray());
	internal static ProfessionalDto ToDto(Professional professional) => new(professional.Id, professional.UserId, professional.Name, professional.TaxId, professional.LicenseNumber, professional.LicenseExpirationDate, professional.Specialty, professional.Status.ToString(), professional.Active);
}
