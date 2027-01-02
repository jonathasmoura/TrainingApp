namespace TraininApp.Domain.Common;

public sealed class UnitOperationalGovernanceException(string errorCode, string message) : DomainException(message)
{
	public string ErrorCode { get; } = errorCode;
}
