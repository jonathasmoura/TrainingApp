using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Domain.Services;

public sealed record MemberTransferResult(
	bool Changed,
	Guid PreviousHomeUnitId,
	Guid NewHomeUnitId,
	bool EnrollmentUpdated);

