using PaymentsService.Application.Abstractions;

namespace PaymentsService.Infrastructure.Persistence;

public class UnitOfWork : IUnitOfWork
{
    private readonly PaymentsDbContext _db;

    public UnitOfWork(PaymentsDbContext db)
    {
        _db = db;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);
}
