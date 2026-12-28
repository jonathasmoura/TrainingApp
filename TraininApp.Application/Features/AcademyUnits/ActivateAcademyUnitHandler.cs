using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class ActivateAcademyUnitCommandHandler(
		IAcademyUnitRepository repository,
		ITimelineService timelineService,
		IUnitOfWork unitOfWork,
		TimeProvider timeProvider) : ICommandHandler<ActivateAcademyUnitCommand, Result>
	{
		public async Task<Result> Handle(ActivateAcademyUnitCommand command, CancellationToken cancellationToken)
		{
			var unit = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
			if (unit is null)
				return Result.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

			// Idempotência: unidade já ativa não gera escrita nem duplicação na Timeline
			if (unit.Active)
				return Result.Success();

			if (await repository.ExistsCodeAsync(unit.Code, unit.Id, cancellationToken))
				return Result.Failure("AcademyUnit.DuplicateCode", $"Já existe outra unidade ativa com o código '{unit.Code}'.");

			if (await repository.ExistsTaxIdAsync(unit.TaxId, unit.Id, cancellationToken))
				return Result.Failure("AcademyUnit.DuplicateTaxId", "Já existe outra unidade ativa cadastrada com este CNPJ.");

			try
			{
				unit.Reactivate(timeProvider.GetUtcNow().UtcDateTime);
				repository.Update(unit);
				await timelineService.AddAcademyUnitActivatedAsync(unit.Id, command.PerformedByUserId, cancellationToken);
				await unitOfWork.SaveChangesAsync(cancellationToken);
			}
			catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "IX_AcademyUnits_Code", StringComparison.OrdinalIgnoreCase))
			{
				return Result.Failure("AcademyUnit.DuplicateCode", $"Já existe outra unidade ativa com o código '{unit.Code}'.");
			}
			catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "IX_AcademyUnits_TaxId", StringComparison.OrdinalIgnoreCase))
			{
				return Result.Failure("AcademyUnit.DuplicateTaxId", "Já existe outra unidade ativa cadastrada com este CNPJ.");
			}

			return Result.Success();
		}
	}
}
