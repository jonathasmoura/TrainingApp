using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Members;

public sealed class UpdateMemberHandler(
	IMemberRepository repository,
	IUnitOfWork unitOfWork,
	TimeProvider timeProvider) : ICommandHandler<UpdateMemberCommand, Result<MemberDto>>
{
	public async Task<Result<MemberDto>> Handle(UpdateMemberCommand command, CancellationToken cancellationToken)
	{
		var member = await repository.GetByIdIncludingInactiveAsync(command.Id, cancellationToken);
		if (member is null) return Result<MemberDto>.Failure("Member.NotFound", "Member not found.");
		var taxId = CreateMemberHandler.NormalizeTaxId(command.TaxId);
		if (await repository.ExistsByTaxIdAsync(taxId, command.Id, cancellationToken)) return Result<MemberDto>.Failure("Member.DuplicateTaxId", "A member with this TaxId already exists.");

		member.Update(
			command.Name.Trim(),
			taxId,
			command.BirthDate,
			command.GuardianName?.Trim(),
			command.GuardianTaxId is null ? null : CreateMemberHandler.NormalizeTaxId(command.GuardianTaxId),
			command.ParQSigned,
			timeProvider.GetUtcNow().UtcDateTime);

		await unitOfWork.SaveChangesAsync(cancellationToken);
		return Result<MemberDto>.Success(CreateMemberHandler.ToDto(member));
	}
}
