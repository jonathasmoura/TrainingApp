using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;
using TraininApp.Domain.ValueObjects;

namespace TraininApp.Domain.Entities;

public sealed class WorkoutPlan : BaseEntity
{
	private WorkoutPlan() { }

	public WorkoutPlan(
		Guid memberId,
		Guid professionalId,
		string goal,
		DateOnly startDate,
		DateOnly expirationDate,
		int version = 1,
		string? notes = null,
		DateTime? utcNow = null)
		: base(utcNow ?? DateTime.UtcNow)
	{
		if (memberId == Guid.Empty)
			throw new DomainException("O membro da ficha de treino é obrigatório.");

		if (professionalId == Guid.Empty)
			throw new DomainException("O profissional prescritor é obrigatório.");

		if (version < 1)
			throw new DomainException("A versão da ficha de treino deve ser maior ou igual a 1.");

		ValidateGoalAndDates(goal, startDate, expirationDate, notes);

		MemberId = memberId;
		ProfessionalId = professionalId;
		Goal = goal.Trim();
		Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
		StartDate = startDate;
		ExpirationDate = expirationDate;
		Version = version;
		Status = EWorkoutPlanStatus.Active;
	}

	public static WorkoutPlan Create(
		Guid memberId,
		Guid professionalId,
		string goal,
		DateOnly startDate,
		DateOnly expirationDate,
		IEnumerable<WorkoutItemInput> items,
		int version = 1,
		string? notes = null,
		DateTime? utcNow = null)
	{
		var itemList = items?.ToList() ?? [];
		if (itemList.Count == 0)
			throw new DomainException("A ficha de treino deve conter ao menos um exercício.");

		var plan = new WorkoutPlan(memberId, professionalId, goal, startDate, expirationDate, version, notes, utcNow);

		foreach (var input in itemList)
		{
			plan.AddItem(
				input.ExerciseId,
				input.Split,
				input.Order,
				input.Sets,
				input.Repetitions,
				input.Weight,
				input.RestSeconds,
				input.Notes,
				utcNow);
		}

		return plan;
	}

	public Guid MemberId { get; private set; }
	public Guid ProfessionalId { get; private set; }
	public string Goal { get; private set; } = string.Empty;
	public string? Notes { get; private set; }
	public int Version { get; private set; }
	public DateOnly StartDate { get; private set; }
	public DateOnly ExpirationDate { get; private set; }
	public EWorkoutPlanStatus Status { get; private set; }
	public DateTime? ClosedAt { get; private set; }
	public byte[] RowVersion { get; private set; } = [];
	public List<WorkoutItem> Items { get; private set; } = [];

	public WorkoutItem AddItem(
		Guid exerciseId,
		string split,
		int order,
		int sets,
		int repetitions,
		decimal? weight,
		int restSeconds,
		string? notes = null,
		DateTime? utcNow = null)
	{
		EnsureMutable();

		var item = new WorkoutItem(Id, exerciseId, split, order, sets, repetitions, weight, restSeconds, notes, utcNow);

		if (Items.Any(existing =>
			existing.ExerciseId == item.ExerciseId &&
			string.Equals(existing.Split, item.Split, StringComparison.OrdinalIgnoreCase)))
		{
			throw new DomainException("Não é permitido duplicar o mesmo exercício na mesma divisão de treino.");
		}

		if (Items.Any(existing =>
			string.Equals(existing.Split, item.Split, StringComparison.OrdinalIgnoreCase) &&
			existing.Order == item.Order))
		{
			throw new DomainException("Já existe um exercício nesta posição da divisão de treino.");
		}

		Items.Add(item);
		return item;
	}

	public void Update(
		string goal,
		DateOnly startDate,
		DateOnly expirationDate,
		string? notes,
		IEnumerable<WorkoutItemInput> items,
		DateTime utcNow)
	{
		EnsureMutable();
		ValidateGoalAndDates(goal, startDate, expirationDate, notes);

		var itemList = items?.ToList() ?? [];
		if (itemList.Count == 0)
			throw new DomainException("A ficha de treino deve conter ao menos um exercício.");

		var newItems = itemList
			.Select(input => new WorkoutItem(
				Id,
				input.ExerciseId,
				input.Split,
				input.Order,
				input.Sets,
				input.Repetitions,
				input.Weight,
				input.RestSeconds,
				input.Notes,
				utcNow))
			.ToList();

		ValidateItemCollectionConsistency(newItems);

		Goal = goal.Trim();
		Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
		StartDate = startDate;
		ExpirationDate = expirationDate;

		Items.Clear();
		Items.AddRange(newItems);

		UpdatedAt = utcNow;
	}

	public void Supersede(DateTime utcNow)
	{
		if (Status != EWorkoutPlanStatus.Active)
			throw new DomainException("Apenas fichas de treino ativas podem ser substituídas por uma nova prescrição.");

		Status = EWorkoutPlanStatus.Superseded;
		ClosedAt = utcNow;
		UpdatedAt = utcNow;
	}

	public void Close(DateTime utcNow)
	{
		if (Status != EWorkoutPlanStatus.Active)
			throw new DomainException("Apenas fichas de treino ativas podem ser encerradas.");

		Status = EWorkoutPlanStatus.Closed;
		ClosedAt = utcNow;
		UpdatedAt = utcNow;
	}

	private void EnsureMutable()
	{
		if (Status != EWorkoutPlanStatus.Active)
			throw new DomainException("Fichas de treino encerradas ou substituídas são imutáveis.");
	}

	private static void ValidateItemCollectionConsistency(IReadOnlyCollection<WorkoutItem> items)
	{
		var duplicatedExercise = items
			.GroupBy(i => new { i.ExerciseId, Split = i.Split.ToUpperInvariant() })
			.Any(g => g.Count() > 1);

		if (duplicatedExercise)
			throw new DomainException("Não é permitido duplicar o mesmo exercício na mesma divisão de treino.");

		var duplicatedOrder = items
			.GroupBy(i => new { i.Order, Split = i.Split.ToUpperInvariant() })
			.Any(g => g.Count() > 1);

		if (duplicatedOrder)
			throw new DomainException("Já existe um exercício nesta posição da divisão de treino.");
	}

	private static void ValidateGoalAndDates(string goal, DateOnly startDate, DateOnly expirationDate, string? notes)
	{
		if (string.IsNullOrWhiteSpace(goal))
			throw new DomainException("O objetivo da ficha de treino é obrigatório.");

		if (goal.Trim().Length > 200)
			throw new DomainException("O objetivo da ficha de treino deve ter no máximo 200 caracteres.");

		if (notes is not null && notes.Trim().Length > 1000)
			throw new DomainException("As observações da ficha de treino devem ter no máximo 1000 caracteres.");

		if (expirationDate < startDate)
			throw new DomainException("A data de validade não pode ser anterior à data de início da ficha.");
	}

	public bool IsExpired(DateOnly today) => ExpirationDate < today;

	public bool IsCurrentlyValid(DateOnly today)
		=> Status == EWorkoutPlanStatus.Active && StartDate <= today && ExpirationDate >= today;
}

