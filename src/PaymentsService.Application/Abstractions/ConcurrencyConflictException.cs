namespace PaymentsService.Application.Abstractions;

public class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception inner)
        : base(message, inner) 
    {
    }
}
