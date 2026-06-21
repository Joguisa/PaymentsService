using PaymentsService.Domain.Entities;

namespace PaymentsService.Application.Abstractions;

public interface ITransferRepository
{
    Task<Transfer?> GetByIdAsync(int id);
    Task<Transfer?> GetByIdempotencyKeyAsync(string idempotencyKey);
    Task AddAsync(Transfer transfer);
}
