using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;
using TraininApp.Application.Exceptions;

namespace TraininApp.Infrastructure.Persistence;

internal static class DbExceptionTranslator
{
	private const int SqlServerUniqueIndexViolation = 2601;
	private const int SqlServerUniqueConstraintViolation = 2627;
	private const int SqlServerDeadlockVictim = 1205;

	private const int SqliteConstraintError = 19;
	private const int SqliteConstraintUniqueExtended = 2067;

	public static async Task<int> ExecuteSaveChangesAsync(Func<Task<int>> saveChangesOperation)
	{
		try
		{
			return await saveChangesOperation();
		}
		catch (DbUpdateConcurrencyException ex)
		{
			throw new ConcurrencyConflictException(
				"O registro foi modificado por outra operação simultânea. Recarregue os dados e tente novamente.",
				ex);
		}
		catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex, out var constraintName))
		{
			throw new UniqueConstraintViolationException(
				"Violação de unicidade ao persistir os dados.",
				constraintName,
				ex);
		}
		catch (Exception ex) when (TryFindSqlException(ex, out var sqlEx) && sqlEx.Number == SqlServerDeadlockVictim)
		{
			throw new ConcurrencyConflictException(
				"Conflito de concorrência (deadlock) ao persistir os dados. Tente novamente.",
				ex);
		}
	}

	private static bool IsUniqueConstraintViolation(DbUpdateException ex, out string? constraintName)
	{
		constraintName = ExtractKnownConstraintName(ex);

		if (TryFindSqlException(ex, out var sqlException))
		{
			return sqlException.Number is SqlServerUniqueIndexViolation or SqlServerUniqueConstraintViolation;
		}

		if (TryFindDbException(ex, out var dbException) && TryGetSqliteErrorCodes(dbException, out var errorCode, out var extendedErrorCode))
		{
			if (errorCode != SqliteConstraintError)
				return false;

			if (extendedErrorCode == SqliteConstraintUniqueExtended)
				return true;

			return GetFullExceptionMessage(ex).Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase);
		}

		var message = GetFullExceptionMessage(ex);
		return message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)
			|| message.Contains("23505", StringComparison.Ordinal);
	}

	private static string? ExtractKnownConstraintName(DbUpdateException ex)
	{
		var message = GetFullExceptionMessage(ex);

		foreach (var known in DbUniqueConstraintNames.KnownConstraints)
		{
			if (message.Contains(known, StringComparison.OrdinalIgnoreCase))
				return known;
		}

		if (message.Contains("UNIQUE constraint failed: IdempotencyRecords.Key", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.IdempotencyRecordsKey;

		if (message.Contains("UNIQUE constraint failed: Enrollments.MemberId", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.EnrollmentsMemberId;

		if (message.Contains("UNIQUE constraint failed: Members.TaxId", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.MembersTaxId;

		if (message.Contains("UNIQUE constraint failed: AcademyUnits.Code", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.AcademyUnitsCode;

		if (message.Contains("UNIQUE constraint failed: UnitCheckIns.UnitId, UnitCheckIns.MemberId, UnitCheckIns.LocalDate", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.UnitCheckInsUnitIdMemberIdLocalDate;

		if (message.Contains("UNIQUE constraint failed: AcademyUnits.Code", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.AcademyUnitsCode;

		if (message.Contains("UNIQUE constraint failed: AcademyUnits.TaxId", StringComparison.OrdinalIgnoreCase))
			return DbUniqueConstraintNames.AcademyUnitsTaxId;

		return null;
	}

	private static bool TryFindSqlException(Exception ex, out SqlException sqlException)
	{
		var current = ex.InnerException;
		while (current is not null)
		{
			if (current is SqlException sqlEx)
			{
				sqlException = sqlEx;
				return true;
			}
			current = current.InnerException;
		}

		sqlException = null!;
		return false;
	}

	private static bool TryFindDbException(Exception ex, out DbException dbException)
	{
		var current = ex.InnerException;
		while (current is not null)
		{
			if (current is DbException dbEx)
			{
				dbException = dbEx;
				return true;
			}
			current = current.InnerException;
		}

		dbException = null!;
		return false;
	}

	private static bool TryGetSqliteErrorCodes(DbException dbException, out int errorCode, out int extendedErrorCode)
	{
		var type = dbException.GetType();
		if (!string.Equals(type.Name, "SqliteException", StringComparison.Ordinal))
		{
			errorCode = 0;
			extendedErrorCode = 0;
			return false;
		}

		var errorCodeProp = type.GetProperty("SqliteErrorCode");
		var extendedProp = type.GetProperty("SqliteExtendedErrorCode");

		errorCode = errorCodeProp?.GetValue(dbException) is int code ? code : 0;
		extendedErrorCode = extendedProp?.GetValue(dbException) is int ext ? ext : 0;
		return true;
	}

	private static string GetFullExceptionMessage(Exception ex)
	{
		var current = ex;
		var messages = new List<string>();
		while (current is not null)
		{
			if (!string.IsNullOrWhiteSpace(current.Message))
				messages.Add(current.Message);
			current = current.InnerException;
		}
		return string.Join(" | ", messages);
	}
}

