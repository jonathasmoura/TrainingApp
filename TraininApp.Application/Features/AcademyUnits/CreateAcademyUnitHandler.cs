using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class CreateAcademyUnitCommandHandler(
		IAcademyUnitRepository repository,
		ITimelineService timelineService,
		IUnitOfWork unitOfWork) : ICommandHandler<CreateAcademyUnitCommand, Result<AcademyUnitDto>>
	{
		public async Task<Result<AcademyUnitDto>> Handle(CreateAcademyUnitCommand command, CancellationToken cancellationToken)
		{
			var normalizedCode = command.Code.Trim().ToUpperInvariant();
			var normalizedTaxId = AcademyUnit.NormalizeTaxId(command.TaxId);

			if (await repository.ExistsCodeAsync(normalizedCode, null, cancellationToken))
				return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateCode", $"Já existe uma unidade ativa com o código '{normalizedCode}'.");

			if (await repository.ExistsTaxIdAsync(normalizedTaxId, null, cancellationToken))
				return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateTaxId", "Já existe uma unidade ativa cadastrada com este CNPJ.");

			AcademyUnit unit;
			try
			{
				unit = new AcademyUnit(
					normalizedCode,
					command.Name,
					normalizedTaxId,
					command.TimeZoneId,
					command.OpeningTime,
					command.ClosingTime,
					command.MaxSimultaneousCapacity,
					command.DefaultSessionDurationMinutes);
			}
			catch (DomainException ex)
			{
				var errorCode = ex.Message.Contains("fuso horário", StringComparison.OrdinalIgnoreCase)
					? "AcademyUnit.InvalidTimeZone"
					: "AcademyUnit.ValidationError";
				return Result<AcademyUnitDto>.Failure(errorCode, ex.Message);
			}

			try
			{
				repository.Add(unit);
				await timelineService.AddAcademyUnitCreatedAsync(unit.Id, command.PerformedByUserId, cancellationToken);
				await unitOfWork.SaveChangesAsync(cancellationToken);
			}
			catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "IX_AcademyUnits_Code", StringComparison.OrdinalIgnoreCase))
			{
				return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateCode", $"Já existe uma unidade ativa com o código '{normalizedCode}'.");
			}
			catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "IX_AcademyUnits_TaxId", StringComparison.OrdinalIgnoreCase))
			{
				return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateTaxId", "Já existe uma unidade ativa cadastrada com este CNPJ.");
			}

			return Result<AcademyUnitDto>.Success(ToDto(unit));
		}

		internal static AcademyUnitDto ToDto(AcademyUnit unit) =>
			new(
				unit.Id,
				unit.Code,
				unit.Name,
				unit.TaxId,
				unit.TimeZoneId,
				unit.Active,
				unit.CreatedAt,
				unit.UpdatedAt,
				unit.OpeningTime,
				unit.ClosingTime,
				unit.MaxSimultaneousCapacity,
				unit.DefaultSessionDurationMinutes);
	}
}
