namespace TalentScout.Data.Repositories;

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct);
    void Clear();
    Task<IDataTransaction> BeginTransactionAsync(CancellationToken ct);
}