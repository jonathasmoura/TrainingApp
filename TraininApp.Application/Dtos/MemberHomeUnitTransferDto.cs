namespace TraininApp.Application.Dtos;

public sealed record MemberHomeUnitTransferDto(
	Guid MemberId,
	Guid PreviousHomeUnitId,
	Guid CurrentHomeUnitId,
	bool EnrollmentUpdated,
	bool Changed);

