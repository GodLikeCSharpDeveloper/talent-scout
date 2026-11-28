using Microsoft.EntityFrameworkCore;
using Npgsql;
using TalentScout.Data.Exceptions;
using TalentScout.Data.Repositories;

namespace TalentScout.Data.Persistence;

public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new PersistenceConflictException("The resource changed concurrently. Reload it before retrying.", exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" or "23503" })
        {
            throw new PersistenceConflictException("A duplicate record or conflicting relationship already exists.", exception);
        }
    }

    public async Task<IDataTransaction> BeginTransactionAsync(CancellationToken ct) => new DataTransaction(await db.Database.BeginTransactionAsync(ct));

    private sealed class DataTransaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction) : IDataTransaction
    {
        public Task CommitAsync(CancellationToken ct) => transaction.CommitAsync(ct);
        public Task RollbackAsync(CancellationToken ct) => transaction.RollbackAsync(ct);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }

    public void Clear()
    {
        db.ChangeTracker.Clear();
    }
}