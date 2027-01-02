using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.DTOs;

namespace TraininApp.Application.Features.Reports;

public sealed record GetNetworkExecutiveReportQuery(
	DateOnly? FromDate,
	DateOnly? ToDate) : IQuery<Result<NetworkExecutiveReportDto>>;
