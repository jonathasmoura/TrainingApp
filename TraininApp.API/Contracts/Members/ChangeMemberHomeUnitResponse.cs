namespace TraininApp.API.Contracts.Members;

public sealed record ChangeMemberHomeUnitResponse(
	Guid MemberId,
	Guid PreviousHomeUnitId,
	Guid CurrentHomeUnitId,
	bool EnrollmentUpdated,
	bool Changed);
