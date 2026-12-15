using System;
using System.Collections.Generic;
using System.Text;

namespace TraininApp.Application.Exceptions
{
	public sealed class UniqueConstraintViolationException(string message, string? constraintName = null, Exception? innerException = null)
		: Exception(message, innerException)
	{
		public string? ConstraintName { get; } = constraintName;
	}
}
