namespace TraininApp.Application.Common;

public sealed record OutboxRequeueOutcome(
	EOutboxRequeueStatus Status,
	Guid? MemberId = null,
	Guid? InstallmentId = null);

