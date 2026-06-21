using Microsoft.EntityFrameworkCore;
using PaymentsService.Application.Abstractions;
using PaymentsService.Domain.Entities;

namespace PaymentsService.Infrastructure.Persistence;

public class TransferRepository : ITransferRepository
{
    private readonly PaymentsDbContext _db;

    public TransferRepository(PaymentsDbContext db)
    {
        _db = db;
    }

    public Task<Transfer?> GetByIdAsync(int id) =>
        _db.Transfers.FirstOrDefaultAsync(t => t.Id == id);

    public Task<Transfer?> GetByIdempotencyKeyAsync(string idempotencyKey) =>
        _db.Transfers.FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey);

    public Task AddAsync(Transfer transfer)
    {
        _db.Transfers.Add(transfer);
        return Task.CompletedTask;
    }
}
