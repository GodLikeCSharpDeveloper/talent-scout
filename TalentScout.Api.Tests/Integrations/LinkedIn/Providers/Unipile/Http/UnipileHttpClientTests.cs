using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;
using TalentScout.Api.Shared;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Tests.Integrations.LinkedIn.Providers.Unipile.Http;

public sealed class UnipileHttpClientTests(DatabaseFixture database) : ApiTestBase(database)
{
    private int invitationRequests;

    [Theory]
    [InlineData(false, 3600)]
    [InlineData(true, 120)]
    public async Task Cannot_resend_yet_stores_a_shared_invitation_restriction_until_the_retry_time(bool retryHeader, int retrySeconds)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await using var provider = await StartInvitationLimitedProviderAsync(retryHeader);
        using var http = provider.CreateUnipileHttpClient();
        var transport = new UnipileHttpClient(http, account.Health);
        var before = DateTimeOffset.UtcNow;

        // Act
        var error = await Record.ExceptionAsync(() => transport.PostAsync<object>("users/invite", new { }, CancellationToken.None));

        // Assert
        Assert.NotNull(Assert.IsType<ApiException>(error).RetryAt);
        var restriction = (await InScopeAsync(
            app,
            services => services.GetRequiredService<ILinkedInAccountRestrictionRepository>()
                .GetAsync(TestConstants.LinkedInAccountId, CancellationToken.None)))!;
        Assert.Equal(LinkedInRestrictionScope.Invitations, restriction.Scope);
        Assert.InRange(restriction.RetryAt!.Value, before.AddSeconds(retrySeconds), DateTimeOffset.UtcNow.AddSeconds(retrySeconds));
    }

    [Fact]
    public async Task Invitation_restriction_prevents_repeated_invitation_HTTP_requests()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await using var provider = await StartInvitationLimitedProviderAsync(false);
        using var http = provider.CreateUnipileHttpClient();
        var transport = new UnipileHttpClient(http, account.Health);
        await Record.ExceptionAsync(() => transport.PostAsync<object>("users/invite", new { }, CancellationToken.None));

        // Act
        var error = await Record.ExceptionAsync(() => transport.PostAsync<object>("users/invite", new { }, CancellationToken.None));

        // Assert
        Assert.IsType<ApiException>(error);
        Assert.Equal(1, invitationRequests);
    }

    [Fact]
    public async Task Invitation_restriction_does_not_block_profile_reads_or_messages()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        await using var account = await LinkedInAccountScope.CreateAsync(app);
        await using var provider = await StartInvitationLimitedProviderAsync(false);
        using var http = provider.CreateUnipileHttpClient();
        var transport = new UnipileHttpClient(http, account.Health);
        await Record.ExceptionAsync(() => transport.PostAsync<object>("users/invite", new { }, CancellationToken.None));

        // Act
        var profile = await transport.GetAsync<UnipileProfile>("users/person", CancellationToken.None);
        var messagesError = await Record.ExceptionAsync(() => account.Health.GuardAsync(LinkedInRestrictionScope.Messages, CancellationToken.None));

        // Assert
        Assert.Equal("person", profile.ProviderId);
        Assert.Null(messagesError);
    }

    [Theory]
    [InlineData(422, "{\"type\":\"errors/cannot_resend\",\"title\":\"Invitation restricted\",\"detail\":\"Wait before resending.\"}", 409, "errors/cannot_resend")]
    [InlineData(422, "<html>upstream error</html>", 409, "Check account connection")]
    [InlineData(429, "{}", 503, "Check account connection")]
    public async Task Provider_failure_preserves_HTTP_status_and_safe_error_details(int providerStatus, string body, int expectedStatus, string expectedReason)
    {
        // Arrange
        await using var provider = await FakeProviderServer.StartAsync(app =>
            app.MapPost("/api/v1/users/invite", () => Results.Text(body, "application/json", statusCode: providerStatus)));
        using var http = provider.CreateUnipileHttpClient();
        var api = new UnipileProfilesApi(new UnipileHttpClient(http));

        // Act
        var exception = await Record.ExceptionAsync(() => api.InviteAsync("account", "recipient", "Hello", CancellationToken.None));

        // Assert
        var error = Assert.IsType<ApiException>(exception);
        Assert.Equal(expectedStatus, error.Status);
        Assert.Contains($"HTTP {providerStatus}", error.DiagnosticDetails);
        Assert.Contains(expectedReason, error.DiagnosticDetails);
        Assert.DoesNotContain("<html>", error.Message);
    }

    private Task<FakeProviderServer> StartInvitationLimitedProviderAsync(bool retryHeader)
    {
        return FakeProviderServer.StartAsync(app =>
        {
            app.MapPost(
                "/api/v1/users/invite",
                (HttpResponse response) =>
                {
                    Interlocked.Increment(ref invitationRequests);
                    if (retryHeader)
                        response.Headers["Retry-After"] = "120";

                    return Results.Json(new { type = "errors/cannot_resend_yet", title = "Cannot resend yet", detail = "Temporary provider limit." }, statusCode: 422);
                });
            app.MapGet("/api/v1/users/person", () => Results.Json(new { provider_id = "person" }));
        });
    }
}