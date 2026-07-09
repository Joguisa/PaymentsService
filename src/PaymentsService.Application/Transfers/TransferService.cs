using PaymentsService.Application.Abstractions;
using PaymentsService.Domain.Entities;
using PaymentsService.Domain.Enums;

namespace PaymentsService.Application.Transfers;

public class TransferService
{
    private readonly IWalletRepository _wallets;
    private readonly IMovementRepository _movements;
    private readonly ITransferRepository _transfers;
    private readonly IUnitOfWork _unitOfWork;

    public TransferService(
        IWalletRepository wallets,
        IMovementRepository movements,
        ITransferRepository transfers,
        IUnitOfWork unitOfWork)
    {
        _wallets = wallets;
        _movements = movements;
        _transfers = transfers;
        _unitOfWork = unitOfWork;
    }

    public async Task<TransferResult> TransferAsync(int fromWalletId, int toWalletId, decimal amount, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return TransferResult.Fail("Idempotency key is required");

        if (amount <= 0)
            return TransferResult.Fail("Amount must be greater than zero");

        var existing = await _transfers.GetByIdempotencyKeyAsync(idempotencyKey);
        if (existing is not null)
            return TransferResult.Ok(); // TODO: return the original transfer instead of an empty Ok (idempotency fingerprint phase)

        const int maxAttempts = 3;

        var from = await _wallets.GetByIdAsync(fromWalletId);
        var to = await _wallets.GetByIdAsync(toWalletId);

        if (from is null || to is null)
            return TransferResult.Fail("Wallet not found");

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (from.Balance < amount)
                return TransferResult.Fail("Insufficient funds");

            from.Balance -= amount;
            to.Balance += amount;

            if (attempt == 1)
            {
                await _movements.AddAsync(new Movement(fromWalletId, amount, MovementType.Debit));
                await _movements.AddAsync(new Movement(toWalletId, amount, MovementType.Credit));
                await _transfers.AddAsync(new Transfer(fromWalletId, toWalletId, amount, idempotencyKey));
            }

            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return TransferResult.Ok();
            }
            catch (UniqueConstraintViolationException)
            {
                var winner = await _transfers.GetByIdempotencyKeyAsync(idempotencyKey);
                if (winner is not null)
                    return TransferResult.Ok();
                throw;
            }
            catch (ConcurrencyConflictException)
            {
                if (attempt == maxAttempts)
                    return TransferResult.Fail("Could not complete transfer due to concurrent updates.");

                await _wallets.ReloadAsync(from, cancellationToken);
                await _wallets.ReloadAsync(to, cancellationToken);
            }
        }

        return TransferResult.Fail("Could not complete transfer");
    }

    public async Task<TransferResult> ReverseAsync(int transferId, CancellationToken cancellationToken = default)
    {
        var transfer = await _transfers.GetByIdAsync(transferId);
        if (transfer is null)
            return TransferResult.Fail(TransferError.NotFound, "Transfer not found");

        if (transfer.Status == TransferStatus.Reversed)
            return TransferResult.Fail(TransferError.Conflict, "Transfer already reversed");

        var from = await _wallets.GetByIdAsync(transfer.FromWalletId);
        var to = await _wallets.GetByIdAsync(transfer.ToWalletId);

        if (from is null || to is null)
            return TransferResult.Fail(TransferError.NotFound, "Wallet not found");

        if (to.Balance < transfer.Amount)
            return TransferResult.Fail("Destination wallet has insufficient funds to reverse");

        to.Balance -= transfer.Amount;
        from.Balance += transfer.Amount;

        await _wallets.UpdateAsync(to);
        await _wallets.UpdateAsync(from);

        await _movements.AddAsync(new Movement(transfer.ToWalletId, transfer.Amount, MovementType.Debit));
        await _movements.AddAsync(new Movement(transfer.FromWalletId, transfer.Amount, MovementType.Credit));

        transfer.Status = TransferStatus.Reversed;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return TransferResult.Ok();
    }
}
