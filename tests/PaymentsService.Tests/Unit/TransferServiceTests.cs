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
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, unitOfWork);

        for (var i = 0; i < 10; i++)
            await service.TransferAsync(1, 2, 0.1m);

        Assert.Equal(1.0m, to.Balance);
        Assert.Equal(99.0m, from.Balance);
    }

    [Fact]
    public async Task TransferAsync_ShouldCommitOnce_WhenTransferSucceeds()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m);

        Assert.True(result.Success);

        await unitOfWork.Received(1).SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldNotCommit_WhenAMovementFails()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        movements.AddAsync(Arg.Any<Movement>())
            .Returns(Task.FromException(new InvalidOperationException("boom")));

        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, unitOfWork);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.TransferAsync(1, 2, 25m));

        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldFail_WhenAmountIsNotPositive()
    {
        var wallets = Substitute.For<IWalletRepository>();
        var movements = Substitute.For<IMovementRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, unitOfWork);

        var result = await service.TransferAsync(1, 2, 0m);

        Assert.False(result.Success);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldFail_WhenFundsAreInsufficient()
    {
        var from = new Wallet { Id = 1, Balance = 5 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, unitOfWork);

        var result = await service.TransferAsync(1, 2, 10m);

        Assert.False(result.Success);
        Assert.Equal("Insufficient funds", result.Error);
        Assert.Equal(5m, from.Balance);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }
}
