using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Integrations.Scheduling.Calendly;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class FakeCalendlyOAuthProvider : IAsyncDisposable
{
    public const string FirstAccessToken = "access-first";
    public const string FirstRefreshToken = "refresh-first";
    public const string SecondAccessToken = "access-second";
    public const string SecondRefreshToken = "refresh-second";
    public const string MissingWebhookScope = "Missing scope: webhooks:read";

    private readonly List<JsonElement> webhookRegistrations = [];
    private int refreshes;
    private FakeProviderServer? server;

    public string UserUri { get; } = "https://api.calendly.com/users/" + Guid.NewGuid();
    public bool DenyRefresh { get; set; }
    public bool DenyWebhooks { get; set; }
    public string? CodeVerifier { get; private set; }
    public int Refreshes => Volatile.Read(ref refreshes);

    public IReadOnlyList<JsonElement> WebhookRegistrations
    {
        get
        {
            lock (webhookRegistrations)
                return webhookRegistrations.ToArray();
        }
    }

    public ValueTask DisposeAsync()
    {
        return server?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    public static async Task<FakeCalendlyOAuthProvider> StartAsync()
    {
        var fake = new FakeCalendlyOAuthProvider();
        fake.server = await FakeProviderServer.StartAsync(fake.Map);

        return fake;
    }

    public void Configure(IServiceCollection services)
    {
        services.Configure<PublicApiOptions>(x => x.BaseUrl = TestConstants.PublicApiUrl);
        services.Configure<CalendlyOptions>(x =>
        {
            x.ClientId = "client";
            x.ClientSecret = "secret";
        });
        services.AddHttpClient<CalendlyOAuthApi>().ConfigureHttpClient(http => http.BaseAddress = server!.BaseAddress);
        services.AddHttpClient<ICalendlyApi, CalendlyApi>().ConfigureHttpClient(http => http.BaseAddress = server!.BaseAddress);
    }

    private void Map(WebApplication app)
    {
        app.MapPost("/oauth/token", IssueTokensAsync);
        app.MapGet(
            "/users/me",
            (HttpContext context) => context.Request.Headers.Authorization.ToString() is "Bearer " + FirstAccessToken or "Bearer " + SecondAccessToken
                ? Results.Json(new { resource = new { uri = UserUri, current_organization = "https://api.calendly.com/organizations/test", name = "Calendly recruiter", scheduling_url = "https://calendly.com/recruiter" } })
                : Results.Unauthorized());
        app.MapGet(
            "/webhook_subscriptions",
            () => DenyWebhooks
                ? Results.Json(new { message = MissingWebhookScope }, statusCode: 403)
                : Results.Json(new { collection = Array.Empty<object>(), pagination = new { next_page_token = (string?)null } }));
        app.MapPost(
            "/webhook_subscriptions",
            async (HttpContext context) =>
            {
                var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body);
                lock (webhookRegistrations)
                    webhookRegistrations.Add(body);

                return Results.Json(new { resource = new { uri = "subscription" } }, statusCode: 201);
            });
    }

    private async Task<IResult> IssueTokensAsync(HttpRequest request)
    {
        if (!request.Headers.Authorization.ToString().StartsWith("Basic ", StringComparison.Ordinal))
            return Results.Unauthorized();

        var form = await request.ReadFormAsync();
        if (form["grant_type"] == "authorization_code")
        {
            CodeVerifier = form["code_verifier"];

            return Tokens(FirstAccessToken, FirstRefreshToken);
        }

        if (DenyRefresh || form["refresh_token"] != FirstRefreshToken)
            return Results.Json(new { error = "invalid_grant" }, statusCode: 400);

        Interlocked.Increment(ref refreshes);

        return Tokens(SecondAccessToken, SecondRefreshToken);
    }

    private static IResult Tokens(string accessToken, string refreshToken)
    {
        return Results.Json(new { access_token = accessToken, refresh_token = refreshToken, expires_in = 7200 });
    }
}