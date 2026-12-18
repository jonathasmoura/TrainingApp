namespace TraininApp.Domain.Common;

public abstract class BaseEntity
{
	protected BaseEntity() { }
	protected BaseEntity(Guid id) => Id = id;
	protected BaseEntity(DateTime utcNow) => CreatedAt = utcNow;
	protected BaseEntity(Guid id, DateTime utcNow)
	{
		Id = id;
		CreatedAt = utcNow;
	}

	public Guid Id { get; protected set; } = Guid.CreateVersion7();
	public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
	public DateTime? UpdatedAt { get; protected set; }
	public bool Active { get; protected set; } = true;

	public void Deactivate() { Active = false; UpdatedAt = DateTime.UtcNow; }
	public void Deactivate(DateTime utcNow) { Active = false; UpdatedAt = utcNow; }
	public void Reactivate() { Active = true; UpdatedAt = DateTime.UtcNow; }
	public void Reactivate(DateTime utcNow) { Active = true; UpdatedAt = utcNow; }
}

