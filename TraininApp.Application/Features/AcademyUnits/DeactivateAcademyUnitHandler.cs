using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class DeactivateAcademyUnitCommandHandler(
	IAcademyUnitRepository repository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<DeactivateAcademyUnitCommand, Result>
	{
		public async Task<Result> Handle(DeactivateAcademyUnitCommand command, CancellationToken cancellationToken)
		{
			if (command.Id == AcademyUnit.DefaultHeadquartersId)
				return Result.Failure("AcademyUnit.CannotDeactivateHeadquarters", "A unidade matriz padrão do sistema não pode ser desativada.");

			var unit = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
			if (unit is null)
				return Result.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

			// Idempotência: unidade já inativa não gera escrita nem duplicação na Timeline
			if (!unit.Active)
				return Result.Success();

			var utcNow = timeProvider.GetUtcNow().UtcDateTime;
			var deactivated = await repository.TryDeactivateIfNoActiveDependenciesAsync(unit, utcNow, cancellationToken);
			if (!deactivated)
				return Result.Failure("AcademyUnit.HasActiveDependencies", "Não é possível desativar a unidade enquanto houver membros ou matrículas ativas vinculadas a ela.");

			await timelineService.AddAcademyUnitDeactivatedAsync(unit.Id, command.PerformedByUserId, cancellationToken);
			await unitOfWork.SaveChangesAsync(cancellationToken);

			return Result.Success();
		}
	}
}
