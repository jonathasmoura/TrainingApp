using TraininApp.Domain.Common;

namespace TraininApp.Domain.Entities;

public sealed class WorkoutItem : BaseEntity
{
	private WorkoutItem() { }

	public WorkoutItem(
		Guid workoutPlanId,
		Guid exerciseId,
		string split,
		int sets,
		int repetitions,
		int restSeconds)
		: this(workoutPlanId, exerciseId, split, order: 1, sets, repetitions, weight: null, restSeconds)
	{
	}

	public WorkoutItem(
		Guid workoutPlanId,
		Guid exerciseId,
		string split,
		int order,
		int sets,
		int repetitions,
		decimal? weight,
		int restSeconds,
		string? notes = null,
		DateTime? utcNow = null)
		: base(utcNow ?? DateTime.UtcNow)
	{
		if (workoutPlanId == Guid.Empty)
			throw new DomainException("A ficha de treino vinculada ao item é obrigatória.");

		if (exerciseId == Guid.Empty)
			throw new DomainException("O exercício vinculado ao item é obrigatório.");

		if (string.IsNullOrWhiteSpace(split))
			throw new DomainException("A divisão (split) do item de treino é obrigatória.");

		var normalizedSplit = split.Trim();
		if (normalizedSplit.Length > 30)
			throw new DomainException("A divisão (split) do item de treino deve ter no máximo 30 caracteres.");

		if (order < 1)
			throw new DomainException("A ordem do exercício deve ser maior ou igual a 1.");

		if (sets is < 1 or > 20)
			throw new DomainException("O número de séries deve estar entre 1 e 20.");

		if (repetitions is < 1 or > 200)
			throw new DomainException("O número de repetições deve estar entre 1 e 200.");

		if (weight is < 0)
			throw new DomainException("A carga (weight) não pode ser negativa.");

		if (restSeconds is < 0 or > 600)
			throw new DomainException("O tempo de descanso deve estar entre 0 e 600 segundos.");

		var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
		if (normalizedNotes?.Length > 300)
			throw new DomainException("As observações do item devem ter no máximo 300 caracteres.");

		WorkoutPlanId = workoutPlanId;
		ExerciseId = exerciseId;
		Split = normalizedSplit;
		Order = order;
		Sets = sets;
		Repetitions = repetitions;
		Weight = weight;
		RestSeconds = restSeconds;
		Notes = normalizedNotes;
	}

	public Guid WorkoutPlanId { get; private set; }
	public Guid ExerciseId { get; private set; }
	public Exercise? Exercise { get; private set; }
	public string Split { get; private set; } = string.Empty;
	public int Order { get; private set; }
	public int Sets { get; private set; }
	public int Repetitions { get; private set; }
	public decimal? Weight { get; private set; }
	public int RestSeconds { get; private set; }
	public string? Notes { get; private set; }
}
