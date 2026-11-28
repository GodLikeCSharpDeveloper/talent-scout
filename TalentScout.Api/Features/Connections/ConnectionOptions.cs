namespace TalentScout.Api.Features.Connections;

public sealed class ConnectionOptions
{
    public string PublicBaseUrl { get; set; } = "";
    public string CalendlyClientId { get; set; } = "";
    public string CalendlyClientSecret { get; set; } = "";
    public string CalendlyScopes { get; set; } = "users:read scheduled_events:read webhooks:read webhooks:write";

    public string Callback(string provider)
    {
        return PublicBaseUrl.TrimEnd('/') + "/api/connections/callback/" + provider;
    }
}