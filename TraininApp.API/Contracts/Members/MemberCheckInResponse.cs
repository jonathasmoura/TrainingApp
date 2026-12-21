namespace TraininApp.API.Contracts.Members;

public sealed record MemberCheckInResponse(
	Guid Id,
	Guid MemberId,
	Guid UnitId,
	string UnitName,
	Guid EnrollmentId,
	DateOnly LocalDate,
	DateTimeOffset CheckedInAtUtc,
	Guid? AuthorizedByUserId);
