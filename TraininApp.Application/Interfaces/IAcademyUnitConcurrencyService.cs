namespace TraininApp.Application.Interfaces;

public interface IAcademyUnitConcurrencyService
{
	Task<TResult> ExecuteWithUnitLocksAsync<TResult>(
		IEnumerable<Guid> unitIds,
		Func<CancellationToken, Task<TResult>> action,
		CancellationToken cancellationToken = default);
}

