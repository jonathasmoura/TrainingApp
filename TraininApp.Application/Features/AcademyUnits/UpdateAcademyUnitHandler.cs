using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class UpdateAcademyUnitCommandHandler(
		IAcademyUnitRepository repository,
		ITimelineService timelineService,
		IUnitOfWork unitOfWork,
		TimeProvider timeProvider) : ICommandHandler<UpdateAcademyUnitCommand, Result<AcademyUnitDto>>
	{
		public async Task<Result<AcademyUnitDto>> Handle(UpdateAcademyUnitCommand command, CancellationToken cancellationToken)
		{
			var unit = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
			if (unit is null)
				return Result<AcademyUnitDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

			var normalizedCode = command.Code.Trim().ToUpperInvariant();
			var normalizedName = command.Name.Trim();
			var normalizedTaxId = AcademyUnit.NormalizeTaxId(command.TaxId);

			string normalizedTimeZone;
			try
			{
				normalizedTimeZone = AcademyUnit.NormalizeAndValidateTimeZone(command.TimeZoneId);
			}
			catch (DomainException ex)
			{
				return Result<AcademyUnitDto>.Failure("AcademyUnit.InvalidTimeZone", ex.Message);
			}

			var targetOpeningTime = command.ApplyOperationalGovernance ? command.OpeningTime : unit.OpeningTime;
			var targetClosingTime = command.ApplyOperationalGovernance ? command.ClosingTime : unit.ClosingTime;
			var targetMaxCapacity = command.ApplyOperationalGovernance ? command.MaxSimultaneousCapacity : unit.MaxSimultaneousCapacity;
			var targetSessionDuration = command.ApplyOperationalGovernance ? command.DefaultSessionDurationMinutes : unit.DefaultSessionDurationMinutes;

			// Idempotência: se nenhum campo mudou, evita escrita e duplicação na Timeline
			if (string.Equals(unit.Code, normalizedCode, StringComparison.Ordinal)
				&& string.Equals(unit.Name, normalizedName, StringComparison.Ordinal)
				&& string.Equals(unit.TaxId, normalizedTaxId, StringComparison.Ordinal)
				&& string.Equals(unit.TimeZoneId, normalizedTimeZone, StringComparison.Ordinal)
				&& unit.OpeningTime == targetOpeningTime
				&& unit.ClosingTime == targetClosingTime
				&& unit.MaxSimultaneousCapacity == targetMaxCapacity
				&& unit.DefaultSessionDurationMinutes == targetSessionDuration)
			{
				return Result<AcademyUnitDto>.Success(CreateAcademyUnitCommandHandler.ToDto(unit));
			}

			if (unit.Active)
			{
				if (await repository.ExistsCodeAsync(normalizedCode, unit.Id, cancellationToken))
					return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateCode", $"Já existe uma unidade ativa com o código '{normalizedCode}'.");

				if (await repository.ExistsTaxIdAsync(normalizedTaxId, unit.Id, cancellationToken))
					return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateTaxId", "Já existe uma unidade ativa cadastrada com este CNPJ.");
			}

			try
			{
				unit.Update(
					normalizedCode,
					normalizedName,
					normalizedTaxId,
					normalizedTimeZone,
					timeProvider.GetUtcNow().UtcDateTime,
					targetOpeningTime,
					targetClosingTime,
					targetMaxCapacity,
					targetSessionDuration);
				repository.Update(unit);
				await timelineService.AddAcademyUnitUpdatedAsync(unit.Id, command.PerformedByUserId, cancellationToken);
				await unitOfWork.SaveChangesAsync(cancellationToken);
			}
			catch (DomainException ex)
			{
				return Result<AcademyUnitDto>.Failure("AcademyUnit.ValidationError", ex.Message);
			}
			catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "IX_AcademyUnits_Code", StringComparison.OrdinalIgnoreCase))
			{
				return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateCode", $"Já existe uma unidade ativa com o código '{normalizedCode}'.");
			}
			catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "IX_AcademyUnits_TaxId", StringComparison.OrdinalIgnoreCase))
			{
				return Result<AcademyUnitDto>.Failure("AcademyUnit.DuplicateTaxId", "Já existe uma unidade ativa cadastrada com este CNPJ.");
			}

			return Result<AcademyUnitDto>.Success(CreateAcademyUnitCommandHandler.ToDto(unit));
		}
	}
}
