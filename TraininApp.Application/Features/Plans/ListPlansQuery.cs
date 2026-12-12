using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Plans;

public sealed record ListPlansQuery(int Page = 1, int PageSize = 20, bool? Active = null, string? Search = null) : IQuery<PagedResult<PlanDto>>;
