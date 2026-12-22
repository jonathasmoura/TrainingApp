namespace TraininApp.Application.Common;

public enum EOutboxRequeueStatus
{
	Requeued = 1,
	NotFound = 2,
	NotInDeadLetter = 3
}

