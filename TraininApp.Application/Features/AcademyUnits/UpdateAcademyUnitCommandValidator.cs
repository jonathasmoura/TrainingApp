using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class UpdateAcademyUnitCommandValidator : AbstractValidator<UpdateAcademyUnitCommand>
	{
		public UpdateAcademyUnitCommandValidator()
		{
			RuleFor(x => x.Id)
				.NotEmpty().WithMessage("O identificador da unidade é obrigatório.");

			RuleFor(x => x.Code)
				.NotEmpty().WithMessage("O código da unidade é obrigatório.")
				.MaximumLength(20).WithMessage("O código da unidade deve ter no máximo 20 caracteres.");

			RuleFor(x => x.Name)
				.NotEmpty().WithMessage("O nome da unidade é obrigatório.")
				.MaximumLength(150).WithMessage("O nome da unidade deve ter no máximo 150 caracteres.");

			RuleFor(x => x.TaxId)
				.NotEmpty().WithMessage("O CNPJ da unidade é obrigatório.")
				.Must(taxId => AcademyUnit.NormalizeTaxId(taxId).Length == 14)
				.WithMessage("O CNPJ da unidade deve conter exatamente 14 dígitos.");

			RuleFor(x => x.TimeZoneId)
				.NotEmpty().WithMessage("O fuso horário da unidade é obrigatório.")
				.MaximumLength(64).WithMessage("O fuso horário deve ter no máximo 64 caracteres.");
		}
	}
}
