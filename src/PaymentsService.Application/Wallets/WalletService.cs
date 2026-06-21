using PaymentsService.Application.Abstractions;
using PaymentsService.Domain.Entities;

namespace PaymentsService.Application.Wallets;

public class WalletService
{
    private readonly IWalletRepository _wallets;
    private readonly IUnitOfWork _unitOfWork;

    public WalletService(IWalletRepository wallets, IUnitOfWork unitOfWork)
    {
        _wallets = wallets;
        _unitOfWork = unitOfWork;
    }

    public async Task<Wallet> CreateAsync(string documentId, string name, decimal initialBalance, CancellationToken cancellationToken = default)
    {
        var wallet = new Wallet
        {
            DocumentId = documentId,
            Name = name,
            Balance = initialBalance,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _wallets.AddAsync(wallet);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return wallet;
    }

    public Task<Wallet?> GetAsync(int id) => _wallets.GetByIdAsync(id);
}
