using Ardalis.Result;
using TalentScout.Data.Repositories;
using TalentScout.Api.Features.LinkedIn.Responses;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Features.LinkedIn.Handlers;

public sealed class GetLinkedInIntegrationStatusHandler(IOptions<LinkedInOptions> options, ILinkedInAccountHealth health, IIntegrationConnectionRepository connections)
{
    public async Task<Result<LinkedInIntegrationStatusResponse>> HandleAsync(CancellationToken ct)
    {
        var ids = await connections.GetConnectedAsync(IntegrationProvider.LinkedIn, null, ct);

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