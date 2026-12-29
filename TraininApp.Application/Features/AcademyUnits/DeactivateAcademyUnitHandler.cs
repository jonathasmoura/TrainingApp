using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.AcademyUnits
{
	public sealed class DeactivateAcademyUnitHandler(
	IAcademyUnitRepository repository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IAcademyUnitConcurrencyService concurrencyService,
	TimeProvider timeProvider) : ICommandHandler<DeactivateAcademyUnitCommand, Result>
	{
		public async Task<Result> Handle(DeactivateAcademyUnitCommand command, CancellationToken cancellationToken)
		{
			if (command.Id == AcademyUnit.DefaultHeadquartersId)
				return Result.Failure("AcademyUnit.CannotDeactivateHeadquarters", "A unidade matriz padrão do sistema não pode ser desativada.");

			return await concurrencyService.ExecuteWithUnitLocksAsync(
				[command.Id],
				async ct =>
				{
					var unit = await repository.GetByIdIncludingInactiveAsync(command.Id, ct);
					if (unit is null)
						return Result.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

					if (!unit.Active)
						return Result.Success();

					var utcNow = timeProvider.GetUtcNow().UtcDateTime;
					var deactivated = await repository.TryDeactivateIfNoActiveDependenciesAsync(unit, utcNow, ct);
					if (!deactivated)
						return Result.Failure("AcademyUnit.HasActiveDependencies", "Não é possível desativar a unidade enquanto houver membros ou matrículas ativas vinculadas a ela.");

					await timelineService.AddAcademyUnitDeactivatedAsync(unit.Id, command.PerformedByUserId, ct);
					await unitOfWork.SaveChangesAsync(ct);

					return Result.Success();
				},
				cancellationToken);
		}
	}
}
