using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Installments;

public sealed class GetInstallmentByIdQueryHandler(
	IInstallmentReadRepository readRepository) : IQueryHandler<GetInstallmentByIdQuery, Result<InstallmentDetailDto>>
{
	public async Task<Result<InstallmentDetailDto>> Handle(
		GetInstallmentByIdQuery query,
		CancellationToken cancellationToken)
	{
		var installment = await readRepository.GetDetailByIdAsync(query.Id, cancellationToken);
		return installment is null
			? Result<InstallmentDetailDto>.Failure("Installment.NotFound", "Parcela não encontrada.")
			: Result<InstallmentDetailDto>.Success(installment);
	}
}

