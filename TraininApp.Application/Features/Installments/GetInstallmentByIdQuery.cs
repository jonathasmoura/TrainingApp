using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Installments;

public sealed record GetInstallmentByIdQuery(Guid Id) : IQuery<Result<InstallmentDetailDto>>;
