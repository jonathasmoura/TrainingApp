namespace TraininApp.Infrastructure.Persistence;

public static class DbUniqueConstraintNames
{
	public const string IdempotencyRecordsKey = "IX_IdempotencyRecords_Key";
	public const string EnrollmentsMemberId = "IX_Enrollments_MemberId";
	public const string MembersTaxId = "IX_Members_TaxId";
	public const string MembersUserId = "IX_Members_UserId";
	public const string ProfessionalsTaxId = "IX_Professionals_TaxId";
	public const string ProfessionalsLicenseNumber = "IX_Professionals_LicenseNumber";
	public const string ProfessionalsUserId = "IX_Professionals_UserId";
	public const string AcademyUnitsCode = "IX_AcademyUnits_Code";
	public const string AcademyUnitsTaxId = "IX_AcademyUnits_TaxId";
	public const string PlansName = "IX_Plans_Name";
	public const string ExercisesName = "IX_Exercises_Name";
	public const string RefreshTokensTokenHash = "IX_RefreshTokens_TokenHash";
	public const string WorkoutPlansMemberIdActive = "IX_WorkoutPlans_MemberId_Active";
	public const string WorkoutPlansMemberIdVersion = "IX_WorkoutPlans_MemberId_Version";
	public const string UnitCheckInsUnitMemberLocalDate = "IX_UnitCheckIns_UnitId_MemberId_LocalDate";
	public const string UnitCheckInsUnitIdMemberIdLocalDate = "IX_UnitCheckIns_UnitId_MemberId_LocalDate";

	public static readonly IReadOnlyList<string> KnownConstraints =
	[
		IdempotencyRecordsKey,
		EnrollmentsMemberId,
		MembersTaxId,
		MembersUserId,
		ProfessionalsTaxId,
		ProfessionalsLicenseNumber,
		ProfessionalsUserId,
		AcademyUnitsCode,
		AcademyUnitsTaxId,
		PlansName,
		ExercisesName,
		RefreshTokensTokenHash,
		WorkoutPlansMemberIdActive,
		WorkoutPlansMemberIdVersion,
		UnitCheckInsUnitMemberLocalDate,
		UnitCheckInsUnitIdMemberIdLocalDate
	];
}
