using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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

    public async Task<IDataTransaction> BeginTransactionAsync(CancellationToken ct)
    {
        return new DataTransaction(await db.Database.BeginTransactionAsync(ct));
    }

    public void Clear()
    {
        db.ChangeTracker.Clear();
    }

    private sealed class DataTransaction(IDbContextTransaction transaction) : IDataTransaction
    {
        public Task CommitAsync(CancellationToken ct)
        {
            return transaction.CommitAsync(ct);
        }

        public Task RollbackAsync(CancellationToken ct)
        {
            return transaction.RollbackAsync(ct);
        }

        public ValueTask DisposeAsync()
        {
            return transaction.DisposeAsync();
        }
    }
}