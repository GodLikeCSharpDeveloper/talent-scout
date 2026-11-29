using System.Text.Json.Nodes;

namespace TalentScout.Api.Tests.Infrastructure;

public static class HttpResponseExtensions
{
    public static async Task<JsonNode> ReadJsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}");

        return JsonNode.Parse(text)!;
    }

    public static async Task<JsonNode> ReadProblemAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.False(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}");

        return JsonNode.Parse(text)!;
    }
}