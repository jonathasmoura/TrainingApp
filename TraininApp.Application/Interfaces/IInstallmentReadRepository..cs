using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Interfaces;

public interface IInstallmentReadRepository
{
	Task<InstallmentDetailDto?> GetDetailByIdAsync(Guid id, CancellationToken cancellationToken = default);

	Task<PagedResult<InstallmentDetailDto>> ListAsync(
		int page,
		int pageSize,
		Guid? enrollmentId,
		Guid? memberId,
		Guid? unitId,
		EInstallmentStatus? status,
		DateOnly? dueDateFrom,
		DateOnly? dueDateTo,
		CancellationToken cancellationToken = default);
}

