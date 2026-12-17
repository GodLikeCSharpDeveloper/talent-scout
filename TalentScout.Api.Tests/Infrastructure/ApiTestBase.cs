using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Ardalis.Result;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Features.Candidates.Handlers;
using TalentScout.Api.Features.Conversations.Handlers;
using TalentScout.Api.Features.Pipeline;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Infrastructure;

[Collection(DatabaseCollection.Name)]
public abstract class ApiTestBase(DatabaseFixture database)
{
    protected const string WebhookSecret = TestConstants.WebhookSecret;
    protected const string ExtensionReturn = TestConstants.ConnectionsReturnUrl;

    protected DatabaseFixture Database { get; } = database;

    protected TestApi CreateApi(Action<IServiceCollection>? configure = null)
    {
        return new TestApi(Database.ConnectionString, configure);
    }

    protected static Task<JsonNode> JsonAsync(HttpResponseMessage response)
    {
        return response.ReadJsonAsync();
    }

    protected static async Task<(Guid Campaign, Guid Enrollment)> SetupAsync(HttpClient client, bool autoApproveCandidates = true, bool autoApproveInterviewInvitations = true)
    {
        var campaign = await JsonAsync(
            await client.PostAsJsonAsync(
                "/api/campaigns",
                new
                {
                    autoApproveCandidates, autoApproveInterviewInvitations,
                    name = "Backend team", jobTitle = ".NET developer", description = "Build APIs", requirements = "C# and PostgreSQL",
                    searchQuery = ".NET", location = "Europe", recruiter = "Recruiter", interviewUrl = "https://calendly.com/example/interview"
                }));
        var campaignId = Guid.Parse(campaign["id"]!.ToString());
        var candidate = await JsonAsync(
            await client.PostAsJsonAsync(
                "/api/candidates",
                new
                {
                    externalId = Guid.NewGuid().ToString(), profileUrl = $"https://www.linkedin.com/in/{Guid.NewGuid()}/?trk=test",
                    name = "Test Candidate", headline = ".NET developer", location = "Europe", experience = "Five years of C#"
                }));
        var enrollment = await JsonAsync(await client.PostAsJsonAsync($"/api/campaigns/{campaignId}/candidates", new { candidateId = candidate["id"]!.ToString() }));
        (await client.PutAsJsonAsync($"/api/campaigns/{campaignId}/status", new { status = "Active" })).EnsureSuccessStatusCode();

        return (campaignId, Guid.Parse(enrollment["id"]!.ToString()));
    }

    protected static async Task<(Guid Campaign, Guid Enrollment)> InterestedAsync(HttpClient client, bool autoInvitations = false)
    {
        var pair = await SetupAsync(client, true, autoInvitations);
        await ScreenProfileAsync(client, pair.Enrollment);
        await SendIntroductionAsync(client, pair.Enrollment);
        await ReplyAsync(client, pair.Enrollment);
        await AnalyzeReplyAsync(client, pair.Enrollment);

        return pair;
    }

    protected static async Task<string> ExecuteCommandAsync(HttpClient client, Guid enrollment, string command)
    {
        return (await JsonAsync(await client.PostAsync($"/api/enrollments/{enrollment}/{command}", null)))["status"]!.ToString();
    }

    protected static Task<string> ScreenProfileAsync(HttpClient client, Guid enrollment)
    {
        return ExecuteCommandAsync(client, enrollment, "screen-profile");
    }

    protected static Task<string> SendIntroductionAsync(HttpClient client, Guid enrollment)
    {
        return ExecuteCommandAsync(client, enrollment, "send-introduction");
    }

    protected static Task<string> AnalyzeReplyAsync(HttpClient client, Guid enrollment)
    {
        return ExecuteCommandAsync(client, enrollment, "analyze-reply");
    }

    protected static Task<string> SendInvitationAsync(HttpClient client, Guid enrollment)
    {
        return ExecuteCommandAsync(client, enrollment, "send-interview-invitation");
    }

    protected static async Task<string> GetStatusAsync(HttpClient client, Guid enrollment)
    {
        return (await JsonAsync(await client.GetAsync($"/api/enrollments/{enrollment}")))["status"]!.ToString();
    }

    protected static async Task ReplyAsync(HttpClient client, Guid enrollment, string? externalId = null)
    {
        (await client.PostAsJsonAsync(
            $"/api/enrollments/{enrollment}/messages/replies",
            new { externalMessageId = externalId ?? Guid.NewGuid().ToString(), content = "Tell me more" })).EnsureSuccessStatusCode();
    }

    protected static async Task<IResult?> AdvanceAsync(TestApi app, Guid enrollment)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var row = await services.GetRequiredService<IEnrollmentRepository>().GetDetailsAsync(enrollment, CancellationToken.None);

        if (row is null || row.Campaign.Status is CampaignStatus.Paused or CampaignStatus.Stopped || row.ApprovalStatus == OutreachApprovalStatus.Excluded)
            return null;
        if (row.Status == CandidateStatus.Found)
            return await services.GetRequiredService<ScreenProfileHandler>().HandleAsync(enrollment, CancellationToken.None);
        if (row.Campaign.Status == CampaignStatus.Active &&
            await services.GetRequiredService<IMessageRepository>().GetNextUnanalyzedReplyAsync(enrollment, CancellationToken.None) is not null)
            return await services.GetRequiredService<AnalyzeReplyHandler>().HandleAsync(enrollment, CancellationToken.None);

        return await services.GetRequiredService<SendPipelineMessagesHandler>().HandleAsync(enrollment, CancellationToken.None);
    }

    protected static async Task<bool> IsScheduledAsync(TestApi app, Guid enrollment)
    {
        using var scope = app.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        var ids = (await repository.GetPendingProfileIdsAsync(10000, CancellationToken.None))
            .Concat(await repository.GetPendingMessageIdsAsync(10000, CancellationToken.None))
            .Concat(await repository.GetPendingReplyIdsAsync(10000, CancellationToken.None));

        return ids.Contains(enrollment);
    }

    protected static CandidateProfile Profile(string? id = null)
    {
        id ??= Guid.NewGuid().ToString();

        return new CandidateProfile(id, "https://www.linkedin.com/in/" + id, "Search Candidate", "Developer", "Europe", "C#");
    }

    protected static async Task ClearRestrictionsAsync(ILinkedInAccountHealth health)
    {
        foreach (var scope in Enum.GetValues<LinkedInRestrictionScope>())
            await health.ClearAsync(scope, CancellationToken.None);
    }

    protected static HttpRequestMessage CalendlyRequest(string body, long? at = null, string? signatureBody = null)
    {
        var timestamp = at ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signed = Encoding.UTF8.GetBytes(timestamp + "." + (signatureBody ?? body));
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(TestConstants.CalendlySigningKey), signed)).ToLowerInvariant();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/calendly") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("Calendly-Webhook-Signature", $"t={timestamp},v1={signature}");

        return request;
    }

    protected static HttpRequestMessage UnipileWebhookRequest(string body, string contentType = "application/json", string? secret = TestConstants.WebhookSecret)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/unipile") { Content = new StringContent(body, Encoding.UTF8, contentType) };
        if (secret is not null)
            request.Headers.Add("X-Unipile-Secret", secret);

        return request;
    }

    protected static async Task<(ApplicationUser User, HttpClient Client)> SignInAsync(TestApi app, string name = "Recruiter")
    {
        var user = new ApplicationUser { LinkedInSubject = "subject-" + Guid.NewGuid().ToString("N"), Name = name };
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        return (user, await CreateSessionClientAsync(app, user.Id));
    }

    protected static async Task<HttpClient> CreateSessionClientAsync(TestApi app, Guid userId)
    {
        using var scope = app.Services.CreateScope();
        var (token, _) = await scope.ServiceProvider.GetRequiredService<SessionService>().CreateAsync(userId, CancellationToken.None);
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    protected static async Task<(ApplicationUser User, HttpClient Client)> SignInAdminAsync(TestApi app)
    {
        using var anonymous = app.CreateClient();
        var response = await anonymous.PostAsJsonAsync("/api/admin/login", new { login = TestConstants.AdminLogin, password = TestConstants.AdminPassword });
        response.EnsureSuccessStatusCode();
        var session = await JsonAsync(response);
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session["sessionToken"]!.ToString());

        return (await app.FindUserAsync(Guid.Parse(session["user"]!["id"]!.ToString())), client);
    }

    protected static async Task<(ApplicationUser User, HttpClient Client)> SignInConnectedAsync(TestApi app, string name = "Recruiter")
    {
        var session = await SignInAsync(app, name);
        await app.AddConnectionAsync(session.User.Id, IntegrationProvider.LinkedIn);

        return session;
    }

    protected static async Task<T> InScopeAsync<T>(TestApi app, Func<IServiceProvider, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();

        return await action(scope.ServiceProvider);
    }

    protected static async Task InScopeAsync(TestApi app, Func<IServiceProvider, Task> action)
    {
        using var scope = app.Services.CreateScope();
        await action(scope.ServiceProvider);
    }

    protected static Task<T> InDatabaseAsync<T>(TestApi app, Func<AppDbContext, Task<T>> action)
    {
        return InScopeAsync(app, services => action(services.GetRequiredService<AppDbContext>()));
    }

    protected static Task InDatabaseAsync(TestApi app, Func<AppDbContext, Task> action)
    {
        return InScopeAsync(app, services => action(services.GetRequiredService<AppDbContext>()));
    }
}