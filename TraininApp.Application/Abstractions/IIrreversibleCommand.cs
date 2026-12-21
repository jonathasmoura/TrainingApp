namespace TraininApp.Application.Abstractions;

public interface IIrreversibleCommand
{
	TimeSpan CommitTimeout => IrreversibleOperationPolicy.DefaultCommitTimeout;
}

