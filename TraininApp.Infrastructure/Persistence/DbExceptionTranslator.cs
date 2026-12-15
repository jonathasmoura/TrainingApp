using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Exceptions;

namespace TraininApp.Infrastructure.Persistence;

internal static class DbExceptionTranslator
{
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
	}

	private static bool IsUniqueConstraintViolation(DbUpdateException ex, out string? constraintName)
	{
		constraintName = null;
		var message = ex.InnerException?.Message ?? ex.Message;

		if (message.Contains("IX_Enrollments_MemberId", StringComparison.OrdinalIgnoreCase))
		{
			constraintName = "IX_Enrollments_MemberId";
			return true;
		}

		if (message.Contains("2601", StringComparison.Ordinal) ||
			message.Contains("2627", StringComparison.Ordinal) ||
			message.Contains("23505", StringComparison.Ordinal) ||
			message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		return false;
	}
}

