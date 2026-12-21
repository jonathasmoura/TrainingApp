namespace TraininApp.Application.Dtos;

public sealed record MemberCheckInDto(
	Guid Id,
	Guid MemberId,
	Guid UnitId,
	string UnitName,
	Guid EnrollmentId,
	DateOnly LocalDate,
	DateTimeOffset CheckedInAtUtc,
	Guid? AuthorizedByUserId);
