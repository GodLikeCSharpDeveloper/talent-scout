using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using TalentScout.Data.Repositories;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Infrastructure.Security;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.Realtime;

public sealed class WorkspaceHub(SessionConnections sessions) : Hub
{
    public static string LegacyGroup => "legacy-workspace";

    public static string SessionGroup(Guid id)
    {
        return "session:" + id.ToString("N");
    }

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (!Guid.TryParse(user?.FindFirstValue(ClaimTypes.NameIdentifier), out _))
        {
            Context.Abort();

            return;
        }

        if (Guid.TryParse(user?.FindFirstValue("session_id"), out var id))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SessionGroup(id));
            sessions.Add(id, Context.ConnectionId, Context.Abort);
        }
        else
            await Groups.AddToGroupAsync(Context.ConnectionId, LegacyGroup);

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Guid.TryParse(Context.User?.FindFirstValue("session_id"), out var id))
            sessions.Remove(id, Context.ConnectionId);

        return base.OnDisconnectedAsync(exception);
    }
}

public sealed record RealtimeIdentity(Guid UserId, Guid? SessionId, string? LegacyKeyHash);

public sealed class RealtimeTickets(IDataProtectionProvider protection, IOptions<SecurityOptions> security, WorkspaceScope workspace)
{
    private readonly ITimeLimitedDataProtector protector = protection.CreateProtector("TalentScout.Realtime.v2").ToTimeLimitedDataProtector();
    private string KeyHash => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(security.Value.ApiKey)));

    public string Issue()
    {
        if (workspace.UserId is not { } owner)
            throw new ApiException(401, "Sign in to TalentScout.");

        return protector.Protect(JsonSerializer.Serialize(new RealtimeIdentity(owner, workspace.SessionId, workspace.SessionId is null ? KeyHash : null)), TimeSpan.FromMinutes(1));
    }

    public RealtimeIdentity? Read(string ticket)
    {
        try
        {
            if (string.IsNullOrEmpty(ticket))
                return null;

            var identity = JsonSerializer.Deserialize<RealtimeIdentity>(protector.Unprotect(ticket));

            if (identity?.SessionId is null && (!security.Value.AllowLegacyApiKey || identity?.LegacyKeyHash != KeyHash))
                return null;

            return identity;
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            return null;
        }
    }
}

public sealed class WorkspaceEvents(IHubContext<WorkspaceHub> hub, IServiceScopeFactory scopes, IOptions<SecurityOptions> security, ILogger<WorkspaceEvents> logger) : IWorkspaceChangePublisher
{
    private async Task<IClientProxy> ClientsAsync(Guid owner)
    {
        using var scope = scopes.CreateScope();
        var ids = await scope.ServiceProvider.GetRequiredService<IIdentityRepository>().GetActiveSessionIdsAsync(owner);
        var groups = ids.Select(WorkspaceHub.SessionGroup).ToList();
        if (security.Value.AllowLegacyApiKey && owner == WorkspaceScope.LegacyOwner)
            groups.Add(WorkspaceHub.LegacyGroup);

        return hub.Clients.Groups(groups);
    }

    private async Task<Guid?> CampaignOwnerAsync(Guid campaignId)
    {
        using var scope = scopes.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ICampaignRepository>().GetOwnerIdAsync(campaignId, CancellationToken.None);
    }

    public async Task NotifyAsync(WorkspaceNotification notification)
    {
        try
        {
            if (await CampaignOwnerAsync(notification.CampaignId) is { } owner)
                await (await ClientsAsync(owner)).SendAsync("WorkspaceNotification", notification);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Realtime notification failed: {ExceptionType}", ex.GetType().Name);
        }
    }

    public async Task ChangedAsync(string[] entities, IEnumerable<Guid> owners)
    {
        try
        {
            foreach (var owner in owners.Distinct())
                await (await ClientsAsync(owner)).SendAsync("WorkspaceChanged", new { entities });
        }
        catch (Exception ex)
        {
            logger.LogWarning("Realtime notification failed: {ExceptionType}", ex.GetType().Name);
        }
    }

    public async Task ProgressAsync(Guid campaignId, Guid? enrollmentId, string operation, string state, int? added = null, int? scanned = null)
    {
        try
        {
            if (await CampaignOwnerAsync(campaignId) is { } owner)
                await (await ClientsAsync(owner)).SendAsync("OperationProgress", new { campaignId, enrollmentId, operation, state, added, scanned, occurredAt = DateTimeOffset.UtcNow });
        }
        catch (Exception ex)
        {
            logger.LogWarning("Realtime progress failed: {ExceptionType}", ex.GetType().Name);
        }
    }
}