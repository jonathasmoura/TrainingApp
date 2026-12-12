using FluentValidation;
using System.Net.Mail;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Professionals;

public sealed class CreateProfessionalCommandValidator : AbstractValidator<CreateProfessionalCommand>
{
	public CreateProfessionalCommandValidator()
	{
		RuleFor(x => x.UserName).NotEmpty().MaximumLength(50);
		RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
		RuleFor(x => x.MobilePhone).NotEmpty().MaximumLength(30);
		RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(100);
		RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
		RuleFor(x => x.TaxId).NotEmpty().Must(IsValidCpf).WithMessage("TaxId must be a valid CPF.");
		RuleFor(x => x.LicenseNumber).NotEmpty().MaximumLength(30);
		RuleFor(x => x.LicenseExpirationDate).GreaterThanOrEqualTo(_ => DateOnly.FromDateTime(DateTime.UtcNow));
		RuleFor(x => x.Specialty).NotEmpty().MaximumLength(100);
	}

	internal static bool IsValidCpf(string? value)
	{
		if (string.IsNullOrWhiteSpace(value)) return false;
		var digits = new string(value.Where(char.IsDigit).ToArray());
		if (digits.Length != 11 || digits.Distinct().Count() == 1) return false;
		var first = CalculateDigit(digits[..9]);
		var second = CalculateDigit(digits[..10]);
		return digits[9] - '0' == first && digits[10] - '0' == second;
	}

	private static int CalculateDigit(string digits)
	{
		var sum = 0;
		for (var index = 0; index < digits.Length; index++) sum += (digits[index] - '0') * (digits.Length + 1 - index);
		var remainder = sum % 11;
		return remainder < 2 ? 0 : 11 - remainder;
	}
}

public sealed class UpdateProfessionalCommandValidator : AbstractValidator<UpdateProfessionalCommand>
{
	public UpdateProfessionalCommandValidator()
	{
		RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
		RuleFor(x => x.LicenseExpirationDate).GreaterThanOrEqualTo(_ => DateOnly.FromDateTime(DateTime.UtcNow));
		RuleFor(x => x.Status).IsInEnum();
		RuleFor(x => x.Specialty).NotEmpty().MaximumLength(100);
	}
}
