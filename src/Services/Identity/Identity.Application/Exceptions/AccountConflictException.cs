namespace Identity.Application.Exceptions;

public sealed class AccountConflictException : Exception
{
    public AccountConflictException(string message)
        : base(message)
    {
    }

    public AccountConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
