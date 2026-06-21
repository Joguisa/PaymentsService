using PaymentsService.Domain.Enums;

namespace PaymentsService.Domain.Entities;

public class Transfer
{
    public int Id { get; set; }
    public int FromWalletId { get; set; }
    public int ToWalletId { get; set; }
    public decimal Amount { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public TransferStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }

    public Transfer()
    {
    }

    public Transfer(int fromWalletId, int toWalletId, decimal amount, string idempotencyKey)
    {
        FromWalletId = fromWalletId;
        ToWalletId = toWalletId;
        Amount = amount;
        IdempotencyKey = idempotencyKey;
        Status = TransferStatus.Completed;
        CreatedAt = DateTime.UtcNow;
    }
}
