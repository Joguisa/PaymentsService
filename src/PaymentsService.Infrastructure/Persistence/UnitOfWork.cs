using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PaymentsService.Application.Abstractions;

namespace PaymentsService.Infrastructure.Persistence;

public class UnitOfWork : IUnitOfWork
{
    private const int UniqueConstraintError = 2627;
    private const int DuplicateKeyError = 2601;

    private readonly PaymentsDbContext _db;

    public UnitOfWork(PaymentsDbContext db)
    {
        _db = db;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("A concurrency conflict occurred.", ex);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw new UniqueConstraintViolationException("A unique constraint was violated.", ex);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sql &&
        (sql.Number == UniqueConstraintError || sql.Number == DuplicateKeyError);
}
