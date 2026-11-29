using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Infrastructure;

public static class RecruitmentClientExtensions
{
    public static Task<HttpResponseMessage> PostEnrollmentCommandAsync(this HttpClient client, Guid enrollment, string command)
    {
        return client.PostAsync($"/api/enrollments/{enrollment}/{command}", null);
    }

    public static Task<HttpResponseMessage> PutCampaignStatusAsync(this HttpClient client, Guid campaign, string status)
    {
        return client.PutAsJsonAsync($"/api/campaigns/{campaign}/status", new { status });
    }

    public static async Task SetCampaignStatusAsync(this HttpClient client, Guid campaign, string status)
    {
        (await client.PutCampaignStatusAsync(campaign, status)).EnsureSuccessStatusCode();
    }

    public static async Task ReceiveReplyToIntroductionAsync(this HttpClient client, Guid enrollment)
    {
        (await client.PostEnrollmentCommandAsync(enrollment, "screen-profile")).EnsureSuccessStatusCode();
        (await client.PostEnrollmentCommandAsync(enrollment, "send-introduction")).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(
            $"/api/enrollments/{enrollment}/messages/replies",
            new { externalMessageId = Guid.NewGuid().ToString(), content = "Tell me more" })).EnsureSuccessStatusCode();
    }
}