using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class FakeProviderServer : IAsyncDisposable
{
    private readonly WebApplication app;

    private FakeProviderServer(WebApplication app)
    {
        this.app = app;
    }

    public Uri BaseAddress => new(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single() + "/");

    public ValueTask DisposeAsync()
    {
        return app.DisposeAsync();
    }

    public static async Task<FakeProviderServer> StartAsync(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        map(app);
        await app.StartAsync();

        return new FakeProviderServer(app);
    }

    public Uri Address(string relativePath)
    {
        return new Uri(BaseAddress, relativePath);
    }
}