using NSubstitute;
using PaymentsService.Application.Abstractions;
using PaymentsService.Application.Transfers;
using PaymentsService.Domain.Entities;
using PaymentsService.Domain.Enums;
using Xunit;

namespace PaymentsService.Tests.Unit;

public class TransferReversalTests
{
    [Fact]
    public async Task ReverseAsync_ShouldRestoreBalancesAndMarkReversed_WhenTransferIsValid()
    {
        var transfer = new Transfer(1, 2, 25m, "key-1");
        var from = new Wallet { Id = 1, Balance = 75 };
        var to = new Wallet { Id = 2, Balance = 25 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        transfers.GetByIdAsync(1).Returns(transfer);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.ReverseAsync(1);

        Assert.True(result.Success);
        Assert.Equal(100m, from.Balance);
        Assert.Equal(0m, to.Balance);
        Assert.Equal(TransferStatus.Reversed, transfer.Status);
        await movements.Received(1).AddAsync(Arg.Is<Movement>(m =>
            m.WalletId == transfer.ToWalletId && m.Type == MovementType.Debit));
        await movements.Received(1).AddAsync(Arg.Is<Movement>(m =>
            m.WalletId == transfer.FromWalletId && m.Type == MovementType.Credit));
        await unitOfWork.Received(1).SaveChangesAsync();
    }

    [Fact]
    public async Task ReverseAsync_ShouldFailNotFound_WhenTransferDoesNotExist()
    {
        var wallets = Substitute.For<IWalletRepository>();
        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.ReverseAsync(99);

        Assert.False(result.Success);
        Assert.Equal(TransferError.NotFound, result.ErrorType);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task ReverseAsync_ShouldFailConflict_WhenAlreadyReversed()
    {
        var transfer = new Transfer(1, 2, 25m, "key-1") { Status = TransferStatus.Reversed };

        var wallets = Substitute.For<IWalletRepository>();
        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        transfers.GetByIdAsync(1).Returns(transfer);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.ReverseAsync(1);

        Assert.False(result.Success);
        Assert.Equal(TransferError.Conflict, result.ErrorType);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task ReverseAsync_ShouldFailNotFound_WhenWalletDoesNotExist()
    {
        var transfer = new Transfer(1, 2, 25m, "key-1");

        var wallets = Substitute.For<IWalletRepository>();

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        transfers.GetByIdAsync(1).Returns(transfer);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.ReverseAsync(1);

        Assert.False(result.Success);
        Assert.Equal(TransferError.NotFound, result.ErrorType);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task ReverseAsync_ShouldFail_WhenDestinationHasInsufficientFunds()
    {
        var transfer = new Transfer(1, 2, 25m, "key-1");
        var from = new Wallet { Id = 1, Balance = 75 };
        var to = new Wallet { Id = 2, Balance = 10 };

        var wallets = Substitute.For<IWalletRepository>();
        wallets.GetByIdAsync(1).Returns(from);
        wallets.GetByIdAsync(2).Returns(to);

        var movements = Substitute.For<IMovementRepository>();
        var transfers = Substitute.For<ITransferRepository>();
        transfers.GetByIdAsync(1).Returns(transfer);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        var service = new TransferService(wallets, movements, transfers, unitOfWork);

        var result = await service.ReverseAsync(1);

        Assert.False(result.Success);
        Assert.Equal(TransferError.Validation, result.ErrorType);
        Assert.Equal(10m, to.Balance); // unchanged
        Assert.Equal(TransferStatus.Completed, transfer.Status);
        await unitOfWork.DidNotReceive().SaveChangesAsync();
    }
}
