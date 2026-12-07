using TraininApp.Application.Common;

namespace TraininApp.Application.Interfaces;

public interface IIdempotencyService
{
	Task<Result> ExecuteAsync(
		string key,
		string requestFingerprint,
		Func<CancellationToken, Task<Result>> operation,
		CancellationToken cancellationToken = default);
}

