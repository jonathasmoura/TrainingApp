namespace TraininApp.API.Contracts.Common;

public sealed record PagedResponse<T>
{
	public PagedResponse(IReadOnlyList<T> items, int page, int pageSize, int totalItems)
	{
		ArgumentNullException.ThrowIfNull(items);
		if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), "Page must be greater than zero.");
		if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize), "PageSize must be between 1 and 100.");
		if (totalItems < 0) throw new ArgumentOutOfRangeException(nameof(totalItems), "TotalItems cannot be negative.");

		Items = items;
		Page = page;
		PageSize = pageSize;
		TotalItems = totalItems;
	}

	public IReadOnlyList<T> Items { get; }
	public int Page { get; }
	public int PageSize { get; }
	public int TotalItems { get; }
	public int TotalPages => TotalItems == 0 ? 0 : (int)Math.Ceiling(TotalItems / (double)PageSize);
	public bool HasNextPage => Page < TotalPages;
	public bool HasPreviousPage => Page > 1 && TotalPages > 0;
}
