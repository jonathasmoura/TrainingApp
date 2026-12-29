using FluentValidation;
using TraininApp.Application.Features.Professionals;

namespace TraininApp.Application.Features.Members;

internal static class MemberValidationRules
{
	internal static bool IsMinor(DateOnly birthDate, DateOnly today)
	{
		var age = today.Year - birthDate.Year;
		if (birthDate > today.AddYears(-age)) age--;
		return age < 18;
	}

	internal static bool HasValidGuardian(DateOnly birthDate, string? guardianName, string? guardianTaxId)
	{
		if (!IsMinor(birthDate, DateOnly.FromDateTime(DateTime.UtcNow))) return true;
		return !string.IsNullOrWhiteSpace(guardianName) && CreateProfessionalCommandValidator.IsValidCpf(guardianTaxId);
	}
}

public sealed class CreateMemberCommandValidator : AbstractValidator<CreateMemberCommand>
{
	public CreateMemberCommandValidator()
	{
		RuleFor(x => x.UserName).NotEmpty().MaximumLength(50);
		RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
		RuleFor(x => x.MobilePhone).NotEmpty().MaximumLength(30);
		RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(100);
		RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
		RuleFor(x => x.TaxId).NotEmpty().Must(CreateProfessionalCommandValidator.IsValidCpf).WithMessage("TaxId must be a valid CPF.");
		RuleFor(x => x.BirthDate).LessThan(DateOnly.FromDateTime(DateTime.UtcNow));
		RuleFor(x => x.GuardianName).MaximumLength(150);
		RuleFor(x => x.GuardianTaxId).Must(value => value is null || CreateProfessionalCommandValidator.IsValidCpf(value)).WithMessage("GuardianTaxId must be a valid CPF.");
		RuleFor(x => x).Must(x => MemberValidationRules.HasValidGuardian(x.BirthDate, x.GuardianName, x.GuardianTaxId)).WithMessage("A valid guardian is required for members under 18.");
		RuleFor(x => x.HomeUnitId)
			.Must(id => id is null || id.Value != Guid.Empty)
			.WithMessage("HomeUnitId must be a non-empty GUID when provided.");
	}
}

public sealed class UpdateMemberCommandValidator : AbstractValidator<UpdateMemberCommand>
{
	public UpdateMemberCommandValidator()
	{
		RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
		RuleFor(x => x.TaxId).NotEmpty().Must(CreateProfessionalCommandValidator.IsValidCpf).WithMessage("TaxId must be a valid CPF.");
		RuleFor(x => x.BirthDate).LessThan(DateOnly.FromDateTime(DateTime.UtcNow));
		RuleFor(x => x.GuardianName).MaximumLength(150);
		RuleFor(x => x.GuardianTaxId).Must(value => value is null || CreateProfessionalCommandValidator.IsValidCpf(value)).WithMessage("GuardianTaxId must be a valid CPF.");
		RuleFor(x => x).Must(x => MemberValidationRules.HasValidGuardian(x.BirthDate, x.GuardianName, x.GuardianTaxId)).WithMessage("A valid guardian is required for members under 18.");
	}
}