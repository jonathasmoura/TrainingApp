using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Members;

public sealed record UpdateMemberCommand(Guid Id, string Name, string TaxId, DateOnly BirthDate, string? GuardianName, string? GuardianTaxId, bool ParQSigned) : ICommand<Result<MemberDto>>;
