using System.Text.Json.Nodes;
using TalentScout.Api.Integrations.LinkedIn.Models;

namespace TalentScout.Api.Tests.Infrastructure;

public static class LinkedInSynchronizationScenario
{
    public static async Task<JsonNode> SynchronizeAsync(this HttpClient client, Guid enrollment)
    {
        return await (await client.PostAsync($"/api/enrollments/{enrollment}/linkedin/sync", null)).ReadJsonAsync();
    }

    public static async Task<JsonNode> SynchronizeInvitationStatusAsync(this TestApi app, HttpClient client, Guid enrollment, ConnectionInvitationStatus? status)
    {
        var disconnected = new LinkedInContactStatus(false, false, false);
        app.LinkedIn.SyncSnapshot = new LinkedInSyncSnapshot(disconnected with { SentInvitationStatus = status }, null, []);
        var synchronized = await client.SynchronizeAsync(enrollment);
        app.LinkedIn.SyncSnapshot = new LinkedInSyncSnapshot(disconnected, null, []);

        return synchronized;
    }
}