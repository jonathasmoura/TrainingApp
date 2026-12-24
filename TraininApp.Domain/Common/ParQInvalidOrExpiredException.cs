namespace TraininApp.Domain.Common;

public sealed class ParQInvalidOrExpiredException(string message) : DomainException(message);
