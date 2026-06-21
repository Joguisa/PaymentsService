namespace PaymentsService.Application.Transfers;

public enum TransferError
{
    None,
    Validation,
    NotFound,
    Conflict
}

public class TransferResult
{
    public bool Success { get; private set; }
    public string? Error { get; private set; }
    public TransferError ErrorType { get; private set; }

    private TransferResult(bool success, string? error, TransferError errorType)
    {
        Success = success;
        Error = error;
        ErrorType = errorType;
    }

    public static TransferResult Ok() => new(true, null, TransferError.None);

    public static TransferResult Fail(string error) => new(false, error, TransferError.Validation);

    public static TransferResult Fail(TransferError errorType, string error) =>
        new(false, error, errorType);
}
