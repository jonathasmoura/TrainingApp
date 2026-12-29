using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Members;

public sealed class CreateMemberHandler(
	IMemberRepository repository,
	IAcademyUnitRepository academyUnitRepository,
	IIdentityService identityService,
	IAcademyUnitConcurrencyService concurrencyService) : ICommandHandler<CreateMemberCommand, Result<MemberDto>>
{
	public async Task<Result<MemberDto>> Handle(CreateMemberCommand command, CancellationToken cancellationToken)
	{
		var targetUnitId = command.HomeUnitId ?? AcademyUnit.DefaultHeadquartersId;

		return await concurrencyService.ExecuteWithUnitLocksAsync(
			[targetUnitId],
			async ct =>
			{
				var unit = await academyUnitRepository.GetByIdIncludingInactiveAsync(targetUnitId, ct);
				if (unit is null)
					return Result<MemberDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

				if (!unit.Active)
					return Result<MemberDto>.Failure("AcademyUnit.Inactive", "Não é possível cadastrar membro em uma unidade inativa.");

				var taxId = NormalizeTaxId(command.TaxId);
				if (await repository.ExistsByTaxIdAsync(taxId, cancellationToken: ct))
					return Result<MemberDto>.Failure("Member.DuplicateTaxId", "A member with this TaxId already exists.");

				var provisioned = await identityService.ProvisionMemberAsync(
					new MemberRegistrationData(
						command.UserName,
						command.Email,
						command.MobilePhone,
						command.Password,
						command.Name,
						taxId,
						command.BirthDate,
						command.GuardianName,
						command.GuardianTaxId,
						targetUnitId),
					ct);

				if (!provisioned.IsSuccess)
					return Result<MemberDto>.Failure(provisioned.Error!.Code, provisioned.Error.Message);

				var member = await repository.GetByIdAsync(provisioned.Value, ct);
				return member is null
					? Result<MemberDto>.Failure("Member.NotFound", "Member not found.")
					: Result<MemberDto>.Success(ToDto(member));
			},
			cancellationToken);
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
			member.Active,
			member.HomeUnitId);
}
