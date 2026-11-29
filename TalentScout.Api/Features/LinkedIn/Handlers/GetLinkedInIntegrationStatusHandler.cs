using Ardalis.Result;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.LinkedIn.Responses;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Data.Entities;
using TalentScout.Data.Repositories;

namespace TalentScout.Api.Features.LinkedIn.Handlers;

public sealed class GetLinkedInIntegrationStatusHandler(ICurrentUser currentUser, IOptions<UnipileLinkedInOptions> options, ILinkedInAccountHealth health, IIntegrationConnectionRepository connections)
{
    public async Task<Result<LinkedInIntegrationStatusResponse>> HandleAsync(CancellationToken ct)
    {
        var ids = await connections.GetConnectedAsync(IntegrationProvider.LinkedIn, null, ct, currentUser.Id);

        return Result<LinkedInIntegrationStatusResponse>.Success(
            new LinkedInIntegrationStatusResponse(
                options.Value.IsConfigured,
                options.Value.Provider,
                "v1",
                ids.Count == 1 ? ids[0].ExternalId : null,
                options.Value.UseInMail,
                !string.IsNullOrWhiteSpace(options.Value.WebhookUrl),
                ids.Count == 1 ? await health.GetAsync(ct) : null));
    }
}