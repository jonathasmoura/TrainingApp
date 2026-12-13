using TraininApp.Domain.Entities;

namespace TraininApp.Application.Interfaces;

public interface ISoftDeleteCascadeService
{
	Task CascadeMemberDeactivationAsync(Member member, CancellationToken cancellationToken = default);
	Task CascadeMemberReactivationAsync(Member member, CancellationToken cancellationToken = default);
	Task CascadeProfessionalDeactivationAsync(Professional professional, CancellationToken cancellationToken = default);
	Task CascadeProfessionalReactivationAsync(Professional professional, CancellationToken cancellationToken = default);
}