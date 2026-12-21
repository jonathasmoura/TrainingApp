namespace TraininApp.Application.Abstractions;

public static class IrreversibleOperationPolicy
{
	public static readonly TimeSpan DefaultCommitTimeout = TimeSpan.FromSeconds(15);
	public static readonly TimeSpan ReconciliationTimeout = TimeSpan.FromSeconds(5);

	public static CancellationTokenSource CreateCommitTokenSource(TimeSpan? customTimeout = null) =>
		new(customTimeout ?? DefaultCommitTimeout);

	public static CancellationTokenSource CreateReconciliationTokenSource() =>
		new(ReconciliationTimeout);
}

