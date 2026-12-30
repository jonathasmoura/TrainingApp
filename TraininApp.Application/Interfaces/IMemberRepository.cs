using TraininApp.Domain.Entities;
using TraininApp.Application.Common;

namespace TraininApp.Application.Interfaces;

public interface IMemberRepository : IRepository<Member>
{
	Task<IReadOnlyList<Member>> ListAsync(CancellationToken cancellationToken = default);
	Task<PagedResult<Member>> ListPagedAsync(
		int page,
		int pageSize,
		bool? active = null,
		bool? parQSigned = null,
		string? search = null,
		Guid? homeUnitId = null,
		CancellationToken cancellationToken = default);
	Task<bool> ExistsByTaxIdAsync(string taxId, Guid? excludeMemberId = null, CancellationToken cancellationToken = default);
	Task<bool> HasActiveEnrollmentsOrPendingInstallmentsAsync(Guid memberId, CancellationToken cancellationToken = default);
	Task<Member?> GetByIdIncludingInactiveAsync(Guid id, CancellationToken cancellationToken = default);
	Task<Guid?> GetHomeUnitIdAsync(Guid memberId, CancellationToken cancellationToken = default);
	void Remove(Member member);
}

