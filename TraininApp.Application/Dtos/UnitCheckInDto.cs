using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record UnitCheckInDto(
	Guid Id,
	Guid UnitId,
	Guid MemberId,
	string MemberName,
	Guid EnrollmentId,
	DateOnly LocalDate,
	DateTimeOffset CheckedInAtUtc,
	Guid? AuthorizedByUserId);

