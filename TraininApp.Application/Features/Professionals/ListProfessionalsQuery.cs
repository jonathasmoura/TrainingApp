using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Professionals;

public sealed record ListProfessionalsQuery(int Page = 1, int PageSize = 20, bool? Active = null, EProfessionalStatus? Status = null, string? Specialty = null, string? Search = null) : IQuery<PagedResult<ProfessionalDto>>;
