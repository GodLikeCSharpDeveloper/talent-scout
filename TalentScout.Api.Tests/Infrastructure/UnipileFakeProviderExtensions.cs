namespace TalentScout.Api.Tests.Infrastructure;

public static class UnipileFakeProviderExtensions
{
    public static Uri UnipileApiAddress(this FakeProviderServer server)
    {
        return server.Address("api/v1/");
    }

    public static HttpClient CreateUnipileHttpClient(this FakeProviderServer server)
    {
        return new HttpClient { BaseAddress = server.UnipileApiAddress() };
    }
}