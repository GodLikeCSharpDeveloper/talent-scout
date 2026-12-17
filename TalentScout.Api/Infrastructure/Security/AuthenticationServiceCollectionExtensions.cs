using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using TalentScout.Api.Application.Abstractions;
using TalentScout.Api.Features.Administration;
using TalentScout.Api.Features.Authentication;
using TalentScout.Api.Features.Realtime;
using TalentScout.Api.Integrations.LinkedIn.Authentication;

namespace TalentScout.Api.Infrastructure.Security;

public static class AuthenticationServiceCollectionExtensions
{
    public static IServiceCollection AddTalentScoutAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<RealtimeTickets>();
        services.AddScoped<SessionService>();
        services.AddScoped<LinkedInSignInService>();
        services.AddScoped<AccountService>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, _ => { })
            .AddScheme<AuthenticationSchemeOptions, UnipileWebhookAuthenticationHandler>(UnipileWebhookAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorization(options =>
        {
            var workspace = new AuthorizationPolicyBuilder(SessionAuthenticationHandler.SchemeName)
                .RequireAuthenticatedUser().AddRequirements(new LinkedInConnectionRequirement()).Build();
            options.DefaultPolicy = workspace;
            options.FallbackPolicy = workspace;
            options.AddPolicy(
                AuthorizationPolicies.Session,
                policy => policy
                    .AddAuthenticationSchemes(SessionAuthenticationHandler.SchemeName).RequireAuthenticatedUser());
            options.AddPolicy(
                AuthorizationPolicies.ConnectAccount,
                policy => policy
                    .AddAuthenticationSchemes(SessionAuthenticationHandler.SchemeName).RequireAuthenticatedUser()
                    .AddRequirements(new LinkedInConnectionRequirement(true)));
            options.AddPolicy(
                AuthorizationPolicies.Admin,
                policy => policy
                    .AddAuthenticationSchemes(SessionAuthenticationHandler.SchemeName).RequireAuthenticatedUser()
                    .AddRequirements(new AdministratorRequirement()));
            options.AddPolicy(
                AuthorizationPolicies.UnipileWebhook,
                policy => policy
                    .AddAuthenticationSchemes(UnipileWebhookAuthenticationHandler.SchemeName).RequireAuthenticatedUser());
        });
        services.AddScoped<IAuthorizationHandler, LinkedInConnectionAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, AdministratorAuthorizationHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();
        services.AddSingleton<SessionConnections>();
        services.AddOptions<LinkedInAuthOptions>().BindConfiguration("LinkedInAuth");
        services.AddOptions<AdministrationOptions>().BindConfiguration("Administration")
            .Validate(x => !x.Enabled || AdminPasswordHasher.IsValid(x.ResolvePasswordHash()), "Administration:PasswordHash must be produced by the hash-password command when Administration:Login is set.")
            .ValidateOnStart();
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
            options.AddPolicy(
                AuthorizationPolicies.AdminSignInRateLimit,
                context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                        { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        services.AddOptions<SecurityOptions>().BindConfiguration("Security")
            .Validate(x => !x.AllowLegacyApiKey || x.ApiKey.Length >= 32, "Security:ApiKey must contain at least 32 characters when legacy access is enabled.").ValidateOnStart();

        return services;
    }
}