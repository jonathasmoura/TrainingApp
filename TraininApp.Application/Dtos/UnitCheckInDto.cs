using TraininApp.Domain.Enums;

namespace TraininApp.Application.Dtos;

public sealed record UnitCheckInDto(
	Guid Id,
	Guid UnitId,
	Guid MemberId,
	Guid EnrollmentId,
	DateTimeOffset CheckedInAtUtc,
	DateOnly LocalDate,
	Guid? AuthorizedByUserId);

