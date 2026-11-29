namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public sealed class CalendlyOptions
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string Scopes { get; set; } = "users:read scheduled_events:read webhooks:read webhooks:write";
    public string WebhookSigningKey { get; set; } = "";
    public string WebhookUrl { get; set; } = "";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(WebhookSigningKey);
}