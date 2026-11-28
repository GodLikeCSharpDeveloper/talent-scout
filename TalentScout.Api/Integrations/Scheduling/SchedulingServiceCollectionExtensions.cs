using TalentScout.Api.Features.Connections;
using TalentScout.Api.Integrations.Scheduling.Calendly;

namespace TalentScout.Api.Integrations.Scheduling;

public static class SchedulingServiceCollectionExtensions
{
    public static IServiceCollection AddSchedulingIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SchedulingOptions>().BindConfiguration("Scheduling")
            .Validate(
                x => string.IsNullOrWhiteSpace(x.WebhookUrl) || (Uri.TryCreate(x.WebhookUrl, UriKind.Absolute, out var uri) &&
                                                                 uri.Scheme == "https" && uri.AbsolutePath == "/api/webhooks/calendly" && string.IsNullOrEmpty(uri.UserInfo) &&
                                                                 string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)),
                "Scheduling:WebhookUrl must be a public HTTPS /api/webhooks/calendly URL.").ValidateOnStart();
        services.AddOptions<SchedulingOptions>().PostConfigure<IOptions<ConnectionOptions>>((x, options) =>
        {
            var origin = options.Value.PublicBaseUrl;
            if (!string.IsNullOrWhiteSpace(origin))
                x.WebhookUrl = origin.TrimEnd('/') + "/api/webhooks/calendly";
        });
        services.AddHttpClient<ICalendlyApi, CalendlyApi>((provider, http) =>
        {
            http.BaseAddress = new Uri("https://api.calendly.com/");
            http.Timeout = TimeSpan.FromSeconds(15);
            http.MaxResponseContentBufferSize = 2 * 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<CalendlyWebhookAdapter>();
        services.AddSingleton<CalendlySignature>();
        services.AddHttpClient<CalendlyOAuthApi>(http =>
        {
            http.BaseAddress = new Uri("https://auth.calendly.com/");
            http.Timeout = TimeSpan.FromSeconds(20);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        return services;
    }
}