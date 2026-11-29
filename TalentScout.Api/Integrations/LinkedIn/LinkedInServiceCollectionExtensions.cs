using FluentValidation;
using Microsoft.AspNetCore.DataProtection;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Models;
using TalentScout.Api.Integrations.LinkedIn.Options;
using TalentScout.Api.Integrations.LinkedIn.Providers.Disabled;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Adapters;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;
using TalentScout.Api.Integrations.LinkedIn.Validators;

namespace TalentScout.Api.Integrations.LinkedIn;

public static class LinkedInServiceCollectionExtensions
{
    public static IServiceCollection AddLinkedInIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<UnipileLinkedInOptions>().Bind(configuration.GetSection("UnipileLinkedIn"))
            .Validate(x => x.Provider is "Disabled" or "Unipile", "UnipileLinkedIn:Provider must be Disabled or Unipile.")
            .Validate<IHostEnvironment>(
                (x, environment) => string.IsNullOrWhiteSpace(x.TestProfileIdentifier) || environment.IsDevelopment(),
                "UnipileLinkedIn:TestProfileIdentifier is only allowed in Development.")
            .Validate(
                x => string.IsNullOrWhiteSpace(x.TestProfileIdentifier) ||
                     (x.TestProfileIdentifier.Length <= 300 && x.TestProfileIdentifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')),
                "UnipileLinkedIn:TestProfileIdentifier must be the public profile identifier, without a URL or query parameters.")
            .Validate(
                x => !x.IsConfigured || (Uri.TryCreate(x.BaseUrl, UriKind.Absolute, out var uri) &&
                                         uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) && uri.AbsolutePath == "/" &&
                                         string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)),
                "UnipileLinkedIn:BaseUrl must be the HTTPS Unipile DSN origin, without an API path.")
            .Validate(
                x => !x.IsConfigured || x.WebhookSecret.Length >= 32,
                "Configure a UnipileLinkedIn:WebhookSecret of at least 32 characters.")
            .ValidateOnStart();
        services.AddOptions<UnipileLinkedInOptions>().PostConfigure<IOptions<PublicApiOptions>>((x, options) =>
        {
            if (!string.IsNullOrWhiteSpace(options.Value.BaseUrl))
                x.WebhookUrl = options.Value.BaseUrl.TrimEnd('/') + "/api/webhooks/unipile";
        });
        services.AddDataProtection().SetApplicationName("TalentScout");
        services.AddHttpClient<IUnipileHttpClient, UnipileHttpClient>((provider, http) =>
        {
            var settings = provider.GetRequiredService<IOptions<UnipileLinkedInOptions>>().Value;
            if (settings.IsConfigured)
            {
                http.BaseAddress = new Uri(settings.BaseUrl.TrimEnd('/') + "/api/v1/");
                http.DefaultRequestHeaders.Add("X-API-KEY", settings.ApiKey);
            }

            http.Timeout = TimeSpan.FromSeconds(30);
            http.MaxResponseContentBufferSize = 4 * 1024 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IUnipileSearchApi, UnipileSearchApi>();
        services.AddScoped<IUnipileProfilesApi, UnipileProfilesApi>();
        services.AddScoped<IUnipileMessagingApi, UnipileMessagingApi>();
        services.AddScoped<IUnipileAdministrationApi, UnipileAdministrationApi>();
        services.AddScoped<ILinkedInAccountAuthentication, UnipileAccountAuthentication>();
        services.AddScoped<ILinkedInAdministration, UnipileAdministrationAdapter>();
        services.AddScoped<DisabledLinkedInGateway>();
        var configured = configuration["UnipileLinkedIn:Provider"] == "Unipile" && !string.IsNullOrWhiteSpace(configuration["UnipileLinkedIn:ApiKey"]);
        if (configured)
        {
            services.AddScoped<ILinkedInGateway, UnipileLinkedInGateway>();
            services.AddScoped<ILinkedInProfiles, UnipileProfilesAdapter>();
            services.AddScoped<ILinkedInContacts, UnipileContactsAdapter>();
            services.AddScoped<ILinkedInConversations, UnipileConversationsAdapter>();
            services.AddScoped<ILinkedInSynchronization, UnipileSynchronizationAdapter>();
            services.AddScoped<ILinkedInSearchParameters, UnipileSearchParametersAdapter>();
        }
        else
        {
            services.AddScoped<ILinkedInGateway>(provider => provider.GetRequiredService<DisabledLinkedInGateway>());
            services.AddScoped<ILinkedInProfiles>(provider => provider.GetRequiredService<DisabledLinkedInGateway>());
            services.AddScoped<ILinkedInContacts>(provider => provider.GetRequiredService<DisabledLinkedInGateway>());
            services.AddScoped<ILinkedInConversations>(provider => provider.GetRequiredService<DisabledLinkedInGateway>());
            services.AddScoped<ILinkedInSynchronization>(provider => provider.GetRequiredService<DisabledLinkedInGateway>());
            services.AddScoped<ILinkedInSearchParameters>(provider => provider.GetRequiredService<DisabledLinkedInGateway>());
        }

        services.AddScoped<IValidator<CandidateProfile>, CandidateProfileValidator>();
        services.AddScoped<IValidator<SentMessage>, SentMessageValidator>();

        return services;
    }
}