using Microsoft.AspNetCore.Authentication;
using System.Threading.RateLimiting;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Features.Realtime;
using TalentScout.Api.Integrations.LinkedIn.Authentication;
using AuthenticationOptions = TalentScout.Api.Features.Authentication.AuthenticationOptions;

namespace TalentScout.Api.Infrastructure.Security;

public static class AuthenticationServiceCollectionExtensions
{
    public static IServiceCollection AddTalentScoutAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<RealtimeTickets>();
        services.AddScoped<SessionService>();
        services.AddScoped<LinkedInSignInService>();
        services.AddScoped<AccountService>();
        services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, _ => { });
        services.AddSingleton<SessionConnections>();
        services.AddOptions<AuthenticationOptions>().BindConfiguration("Authentication");
        services.AddSingleton<LinkedInIdentityValidator>();
        services.AddHttpClient<LinkedInOpenIdClient>(http =>
            {
                http.Timeout = TimeSpan.FromSeconds(20);
                http.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.AddPolicy(
                "sign-in",
                context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                        { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        services.AddOptions<SecurityOptions>().BindConfiguration("Security")
            .Validate(x => !x.AllowLegacyApiKey || x.ApiKey.Length >= 32, "Security:ApiKey must contain at least 32 characters when legacy access is enabled.").ValidateOnStart();
        return services;
    }
}
