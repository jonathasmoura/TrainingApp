using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Professionals;

public sealed record GetProfessionalByIdQuery(Guid Id) : IQuery<Result<ProfessionalDto>>;
