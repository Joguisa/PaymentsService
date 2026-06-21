using PaymentsService.Domain.Entities;

namespace PaymentsService.Application.Abstractions;

public interface ITransferRepository
{
    Task<Transfer?> GetByIdempotencyKeyAsync(string idempotencyKey);
    Task AddAsync(Transfer transfer);
}
