using NSubstitute;
using PaymentsService.Application.Abstractions;
using PaymentsService.Application.Transfers;
using PaymentsService.Domain.Entities;
using Xunit;

namespace PaymentsService.Tests.Unit;

public class TransferServiceTests
{
    [Fact]
    public async Task TransferAsync_ShouldPreserveExactBalance_WhenAccumulatingFractionalAmounts()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var service = new TransferService(wallets, movements);

        for (var i = 0; i < 10; i++)
            await service.TransferAsync(1, 2, 0.1m);

        Assert.Equal(1.0m, to.Balance);
        Assert.Equal(99.0m, from.Balance);
    }
}
