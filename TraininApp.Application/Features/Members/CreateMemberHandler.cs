using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Members;

public sealed class CreateMemberHandler(IMemberRepository repository, IIdentityService identityService) : ICommandHandler<CreateMemberCommand, Result<MemberDto>>
{
	public async Task<Result<MemberDto>> Handle(CreateMemberCommand command, CancellationToken cancellationToken)
	{
		var taxId = NormalizeTaxId(command.TaxId);
		if (await repository.ExistsByTaxIdAsync(taxId, cancellationToken: cancellationToken)) return Result<MemberDto>.Failure("Member.DuplicateTaxId", "A member with this TaxId already exists.");

		var provisioned = await identityService.ProvisionMemberAsync(new MemberRegistrationData(command.UserName, command.Email, command.MobilePhone, command.Password, command.Name, taxId, command.BirthDate, command.GuardianName, command.GuardianTaxId), cancellationToken);
		if (!provisioned.IsSuccess) return Result<MemberDto>.Failure(provisioned.Error!.Code, provisioned.Error.Message);
		var member = await repository.GetByIdAsync(provisioned.Value, cancellationToken);
		return member is null ? Result<MemberDto>.Failure("Member.NotFound", "Member not found.") : Result<MemberDto>.Success(ToDto(member));
	}

	internal static string NormalizeTaxId(string value) => new(value.Where(char.IsDigit).ToArray());
	internal static MemberDto ToDto(Member member) =>
		new(
			member.Id,
			member.UserId,
			member.Name,
			member.TaxId,
			member.BirthDate,
			member.GuardianName,
			member.GuardianTaxId,
			member.ParQSigned,
			member.ParQSignedAtUtc,
			member.GetParQExpirationLocalDate(),
			member.Active);
}
