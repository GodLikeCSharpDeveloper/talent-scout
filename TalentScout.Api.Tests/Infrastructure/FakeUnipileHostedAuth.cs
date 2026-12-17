using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Infrastructure.Http;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Http;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class FakeUnipileHostedAuth : IAsyncDisposable
{
    public const string LoginUrl = "https://account.unipile.com/test-login";
    public const string AccountName = "Unipile recruiter";
    public const string NonLinkedInAccountId = "not-linkedin";

    private readonly List<JsonElement> links = [];
    private FakeProviderServer? server;

    public JsonElement LastLink
    {
        get
        {
            lock (links)
                return links[^1];
        }
    }

    public string LastTicket => QueryHelpers.ParseQuery(new Uri(LastLink.GetProperty("notify_url").GetString()!).Query)["ticket"].ToString();

    public string LastCallback => new Uri(LastLink.GetProperty("notify_url").GetString()!).PathAndQuery;

    public ValueTask DisposeAsync()
    {
        return server?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    public static async Task<FakeUnipileHostedAuth> StartAsync()
    {
        var fake = new FakeUnipileHostedAuth();
        fake.server = await FakeProviderServer.StartAsync(fake.Map);

        return fake;
    }

    public void Configure(IServiceCollection services)
    {
        services.Configure<PublicApiOptions>(x => x.BaseUrl = TestConstants.PublicApiUrl);
        services.AddHttpClient<IUnipileHttpClient, UnipileHttpClient>().ConfigureHttpClient(http => http.BaseAddress = server!.Address("api/v1/"));
    }

    private void Map(WebApplication app)
    {
        app.MapPost(
            "/api/v1/hosted/accounts/link",
            async (HttpContext context) =>
            {
                var link = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body);
                lock (links)
                    links.Add(link);

                return Results.Json(new { url = LoginUrl });
            });
        app.MapGet(
            "/api/v1/accounts/{id}",
            (string id) => Results.Json(new { id, name = AccountName, type = id == NonLinkedInAccountId ? "GOOGLE" : "LINKEDIN" }));
    }
}