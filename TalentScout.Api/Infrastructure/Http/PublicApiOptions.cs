namespace TalentScout.Api.Infrastructure.Http;

public sealed class PublicApiOptions
{
    public string BaseUrl { get; set; } = "";

    public string Callback(string provider)
    {
        return BaseUrl.TrimEnd('/') + "/api/connections/callback/" + provider;
    }
}