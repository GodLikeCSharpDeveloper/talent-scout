using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Data.Repositories;

public sealed class LinkedInAccountRestrictionRepository(AppDbContext db) : ILinkedInAccountRestrictionRepository
{
    public Task<LinkedInAccountRestriction?> GetAsync(string accountId, CancellationToken ct)
    {
        return db.LinkedInAccountRestrictions.AsNoTracking().SingleOrDefaultAsync(x => x.AccountId == accountId, ct);
    }

    public async Task StoreAsync(LinkedInAccountRestriction item, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $@"
            INSERT INTO ""LinkedInAccountRestrictions"" (""AccountId"", ""Scope"", ""Code"", ""Reason"", ""ObservedAt"", ""RetryAt"")
            VALUES ({item.AccountId}, {(int)item.Scope}, {item.Code}, {item.Reason}, {item.ObservedAt}, {item.RetryAt})
            ON CONFLICT (""AccountId"") DO UPDATE SET ""Scope"" = EXCLUDED.""Scope"", ""Code"" = EXCLUDED.""Code"",
              ""Reason"" = EXCLUDED.""Reason"", ""ObservedAt"" = EXCLUDED.""ObservedAt"", ""RetryAt"" = EXCLUDED.""RetryAt""
            WHERE ""LinkedInAccountRestrictions"".""Scope"" <= EXCLUDED.""Scope"" OR ""LinkedInAccountRestrictions"".""RetryAt"" <= {item.ObservedAt}",
            ct);
    }

    public async Task<bool> ClearAsync(string accountId, LinkedInRestrictionScope scope, CancellationToken ct)
    {
        return await db.LinkedInAccountRestrictions.Where(x => x.AccountId == accountId && x.Scope == scope).ExecuteDeleteAsync(ct) > 0;
    }
}