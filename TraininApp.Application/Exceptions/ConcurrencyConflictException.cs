using System;
using System.Collections.Generic;
using System.Text;

namespace TraininApp.Application.Exceptions
{
	public sealed class ConcurrencyConflictException(string message, Exception? innerException = null)
		: Exception(message, innerException);
}
