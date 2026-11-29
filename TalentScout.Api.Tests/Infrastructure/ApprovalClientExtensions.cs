using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TalentScout.Api.Tests.Infrastructure;

public static class ApprovalClientExtensions
{
    public static Task<HttpResponseMessage> PutApprovalSettingsAsync(this HttpClient client, Guid campaign, object settings)
    {
        return client.PutAsJsonAsync($"/api/campaigns/{campaign}/approval-settings", settings);
    }

    public static async Task SetApprovalSettingsAsync(this HttpClient client, Guid campaign, object settings)
    {
        (await client.PutApprovalSettingsAsync(campaign, settings)).EnsureSuccessStatusCode();
    }

    public static Task<HttpResponseMessage> SelectEnrollmentsAsync(this HttpClient client, Guid campaign, string action, params Guid[] enrollments)
    {
        return client.PostAsJsonAsync($"/api/campaigns/{campaign}/{action}", new { enrollmentIds = enrollments });
    }

    public static async Task StartOutreachAsync(this HttpClient client, Guid campaign, params Guid[] enrollments)
    {
        (await client.SelectEnrollmentsAsync(campaign, "outreach/start", enrollments)).EnsureSuccessStatusCode();
    }

    public static async Task ExcludeAsync(this HttpClient client, Guid campaign, params Guid[] enrollments)
    {
        (await client.SelectEnrollmentsAsync(campaign, "outreach/exclude", enrollments)).EnsureSuccessStatusCode();
    }

    public static Task<HttpResponseMessage> PostApproveInvitationsAsync(this HttpClient client, Guid campaign, params Guid[] enrollments)
    {
        return client.SelectEnrollmentsAsync(campaign, "interview-invitations/approve", enrollments);
    }

    public static Task<HttpResponseMessage> PostRejectInvitationsAsync(this HttpClient client, Guid campaign, params Guid[] enrollments)
    {
        return client.SelectEnrollmentsAsync(campaign, "interview-invitations/reject", enrollments);
    }

    public static async Task ApproveInvitationsAsync(this HttpClient client, Guid campaign, params Guid[] enrollments)
    {
        (await client.PostApproveInvitationsAsync(campaign, enrollments)).EnsureSuccessStatusCode();
    }

    public static async Task RejectInvitationsAsync(this HttpClient client, Guid campaign, params Guid[] enrollments)
    {
        (await client.PostRejectInvitationsAsync(campaign, enrollments)).EnsureSuccessStatusCode();
    }

    public static async Task<JsonNode> GetEnrollmentAsync(this HttpClient client, Guid enrollment)
    {
        return await (await client.GetAsync($"/api/enrollments/{enrollment}")).ReadJsonAsync();
    }
}