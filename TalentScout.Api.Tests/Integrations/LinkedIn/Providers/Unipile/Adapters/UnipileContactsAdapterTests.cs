using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;

namespace TalentScout.Api.Tests.Integrations.LinkedIn.Providers.Unipile.Adapters;

public sealed class UnipileContactsAdapterTests
{
    [Theory]
    [InlineData("IGNORED", "SENT", ConnectionInvitationStatus.Declined)]
    [InlineData("WITHDRAWN", "SENT", ConnectionInvitationStatus.Withdrawn)]
    [InlineData("IGNORED", "RECEIVED", null)]
    [InlineData("NEW_PROVIDER_STATUS", "SENT", null)]
    [InlineData("PENDING", "SENT", ConnectionInvitationStatus.Pending)]
    public async Task Status_preserves_the_reason_only_for_our_sent_invitation(string status, string type, ConnectionInvitationStatus? expected)
    {
        // Arrange
        await using var provider = await FakeProviderServer.StartAsync(app =>
            app.MapGet("/api/v1/users/recipient", () => Results.Json(new { invitation = new { type, status } })));
        using var http = provider.CreateUnipileHttpClient();
        var adapter = new UnipileContactsAdapter(
            new TestAccountContext("account"),
            new UnipileProfilesApi(new UnipileHttpClient(http)),
            Options.Create(new UnipileLinkedInOptions()));

        // Act
        var result = await adapter.GetStatusAsync("recipient", CancellationToken.None);

        // Assert
        Assert.Equal(expected, result.SentInvitationStatus);
        Assert.Equal(expected == ConnectionInvitationStatus.Pending, result.InvitationPending);
    }
}