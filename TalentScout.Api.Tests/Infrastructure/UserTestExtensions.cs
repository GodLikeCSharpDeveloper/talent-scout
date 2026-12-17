using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Tests.Infrastructure;

public static class UserTestExtensions
{
    public static async Task UpdateUserAsync(this TestApi app, Guid id, Action<ApplicationUser> change)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        change(await db.Users.SingleAsync(x => x.Id == id));
        await db.SaveChangesAsync();
    }

    public static async Task<ApplicationUser> FindUserAsync(this TestApi app, Guid id)
    {
        using var scope = app.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleAsync(x => x.Id == id);
    }

    public static async Task<List<AdminAction>> AdminActionsForAsync(this TestApi app, Guid targetUserId)
    {
        using var scope = app.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AdminActions.AsNoTracking()
            .Where(x => x.TargetUserId == targetUserId).OrderBy(x => x.OccurredAt).ToListAsync();
    }
}