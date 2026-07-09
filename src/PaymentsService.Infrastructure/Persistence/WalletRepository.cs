using Microsoft.EntityFrameworkCore;
using PaymentsService.Application.Abstractions;
using PaymentsService.Domain.Entities;

namespace PaymentsService.Infrastructure.Persistence;

public class WalletRepository : IWalletRepository
{
    private readonly PaymentsDbContext _db;

    public WalletRepository(PaymentsDbContext db)
    {
        _db = db;
    }

    public Task<Wallet?> GetByIdAsync(int id) =>
        _db.Wallets.FirstOrDefaultAsync(w => w.Id == id);

    public Task AddAsync(Wallet wallet)
    {
        _db.Wallets.Add(wallet);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Wallet wallet)
    {
        wallet.UpdatedAt = DateTime.UtcNow;
        _db.Wallets.Update(wallet);
        return Task.CompletedTask;
    }

    public Task ReloadAsync(Wallet wallet, CancellationToken cancellationToken = default) =>
        _db.Entry(wallet).ReloadAsync(cancellationToken);
}
