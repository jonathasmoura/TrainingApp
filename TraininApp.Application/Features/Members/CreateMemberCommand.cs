using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.Members;

public sealed record CreateMemberCommand(string UserName, string Email, string MobilePhone, string Password, string Name, string TaxId, DateOnly BirthDate, string? GuardianName, string? GuardianTaxId,
	Guid? HomeUnitId = null) : ICommand<Result<MemberDto>>;
