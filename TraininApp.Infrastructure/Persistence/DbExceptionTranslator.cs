using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Exceptions;

namespace TraininApp.Infrastructure.Persistence;

internal static class DbExceptionTranslator
{
	private const int SqlServerUniqueIndexViolation = 2601;
	private const int SqlServerUniqueConstraintViolation = 2627;
	private const int SqlServerDeadlockVictim = 1205;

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

