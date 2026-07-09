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
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        for (var i = 0; i < 10; i++)
            await service.TransferAsync(1, 2, 0.1m, $"key-{i}");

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
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "key-1");

        Assert.True(result.Success);
        await unitOfWork.Received(1).SaveChangesAsync();
        await transfers.Received(1).AddAsync(Arg.Any<Transfer>());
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

        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.TransferAsync(1, 2, 25m, "key-1"));

        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldFail_WhenAmountIsNotPositive()
    {
        var wallets = Substitute.For<IWalletRepository>();
        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 0m, "key-1");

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
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 10m, "key-1");

        Assert.False(result.Success);
        Assert.Equal("Insufficient funds", result.Error);
        Assert.Equal(5m, from.Balance);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldFail_WhenWalletNotFound()
    {
        var wallets = Substitute.For<IWalletRepository>();

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "key-1");

        Assert.False(result.Success);
        Assert.Equal("Wallet not found", result.Error);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldFail_WhenIdempotencyKeyIsMissing()
    {
        var wallets = Substitute.For<IWalletRepository>();
        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "");

        Assert.False(result.Success);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldNotReapply_WhenKeyAlreadyProcessed()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        transfers.GetByIdempotencyKeyAsync("dup-key").Returns(new Transfer(1, 2, 25m, "dup-key"));

        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "dup-key");

        Assert.True(result.Success);
        Assert.Equal(100m, from.Balance);
        Assert.Equal(0m, to.Balance);
        await transfers.DidNotReceive().AddAsync(Arg.Any<Transfer>());
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task TransferAsync_ShouldReturnOriginal_WhenConcurrentDuplicateHitsUniqueIndex()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        transfers.GetByIdempotencyKeyAsync("race-key")
            .Returns((Transfer?)null, new Transfer(1, 2, 25m, "race-key"));

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SaveChangesAsync()
            .Returns(Task.FromException(new UniqueConstraintViolationException("dup", new Exception())));

        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "race-key");

        Assert.True(result.Success);
    }

    [Fact]
    public async Task TransferAsync_ShouldRetryAndSucceed_WhenConcurrencyConflictOccursOnce()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);
        
        wallets.When(w => w.ReloadAsync(from)).Do(_ => from.Balance = 100);
        wallets.When(w => w.ReloadAsync(to)).Do(_ => to.Balance = 0);

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SaveChangesAsync().Returns(
            Task.FromException(new ConcurrencyConflictException("conflict", new Exception())),
            Task.CompletedTask);

        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "key-1");

        Assert.True(result.Success);
        Assert.Equal(75m, from.Balance);
        Assert.Equal(25m, to.Balance);
        await unitOfWork.Received(2).SaveChangesAsync();
        await wallets.Received(1).ReloadAsync(from);
        await wallets.Received(1).ReloadAsync(to);
        await movements.Received(2).AddAsync(Arg.Any<Movement>());
        await transfers.Received(1).AddAsync(Arg.Any<Transfer>());
    }

    [Fact]
    public async Task TransferAsync_ShouldFail_WhenConcurrencyConflictPersistsAfterMaxAttempts()
    {
        var from = new Wallet { Id = 1, Balance = 100 };
        var to = new Wallet { Id = 2, Balance = 0 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);
        wallets.When(w => w.ReloadAsync(from)).Do(_ => from.Balance = 100);
        wallets.When(w => w.ReloadAsync(to)).Do(_ => to.Balance = 0);

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SaveChangesAsync().Returns(
            Task.FromException(new ConcurrencyConflictException("conflict", new Exception())));

        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.TransferAsync(1, 2, 25m, "key-1");

        Assert.False(result.Success);
        Assert.Equal("Could not complete transfer due to concurrent updates.", result.Error);
        await unitOfWork.Received(3).SaveChangesAsync();
        await wallets.Received(2).ReloadAsync(from);
        await wallets.Received(2).ReloadAsync(to);
    }
}
