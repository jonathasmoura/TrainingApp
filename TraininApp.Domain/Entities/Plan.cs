using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;

public sealed class Plan : BaseEntity
{
	private Plan() { }

	public Plan(
		string name,
		decimal monthlyBaseAmount,
		decimal enrollmentFee,
		int durationMonths,
		int daysPerWeek,
		EPlanAccessScope accessScope = EPlanAccessScope.SingleUnit,
		int lockInMonths = 0,
		decimal cancellationFeePercentage = 0m)
	{
		Name = name;
		MonthlyBaseAmount = monthlyBaseAmount;
		EnrollmentFee = enrollmentFee;
		DurationMonths = durationMonths;
		DaysPerWeek = daysPerWeek;
		AccessScope = accessScope;
		LockInMonths = lockInMonths;
		CancellationFeePercentage = cancellationFeePercentage;
	}

	public string Name { get; private set; } = string.Empty;
	public decimal MonthlyBaseAmount { get; private set; }
	public decimal EnrollmentFee { get; private set; }
	public int DurationMonths { get; private set; }
	public int DaysPerWeek { get; private set; }
	public EPlanAccessScope AccessScope { get; private set; } = EPlanAccessScope.SingleUnit;
	public int LockInMonths { get; private set; }
	public decimal CancellationFeePercentage { get; private set; }

	public void Update(string name, decimal monthlyBaseAmount, decimal enrollmentFee, int durationMonths, int daysPerWeek)
		=> Update(name, monthlyBaseAmount, enrollmentFee, durationMonths, daysPerWeek, AccessScope, LockInMonths, CancellationFeePercentage);

	public void Update(
		string name,
		decimal monthlyBaseAmount,
		decimal enrollmentFee,
		int durationMonths,
		int daysPerWeek,
		EPlanAccessScope accessScope,
		int lockInMonths,
		decimal cancellationFeePercentage)
	{
		Name = name;
		MonthlyBaseAmount = monthlyBaseAmount;
		EnrollmentFee = enrollmentFee;
		DurationMonths = durationMonths;
		DaysPerWeek = daysPerWeek;
		AccessScope = accessScope;
		LockInMonths = lockInMonths;
		CancellationFeePercentage = cancellationFeePercentage;
		UpdatedAt = DateTime.UtcNow;
	}
}

