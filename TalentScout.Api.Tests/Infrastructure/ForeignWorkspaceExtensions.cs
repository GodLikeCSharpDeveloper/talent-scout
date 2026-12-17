using System.Net;
using System.Text;

namespace TalentScout.Api.Tests.Infrastructure;

public static class ForeignWorkspaceExtensions
{
    public static Task<HttpResponseMessage> SendJsonAsync(this HttpClient client, string method, string path, string? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return client.SendAsync(request);
    }

    public static async Task AssertHiddenAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{response.StatusCode}: {text}");
        Assert.Contains("not found", text, StringComparison.OrdinalIgnoreCase);
    }
}