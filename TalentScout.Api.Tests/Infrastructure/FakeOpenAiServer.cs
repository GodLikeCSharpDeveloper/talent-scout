using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using OpenAI;
using OpenAI.Chat;
using TalentScout.Api.Integrations.Ai.Providers.OpenAi;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class FakeOpenAiServer : IAsyncLifetime
{
    private readonly List<JsonNode> requests = [];
    private FakeProviderServer? server;

    public string BaseUrl { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable("TALENTSCOUT_OPENAI_SIMULATION_URL");
        if (!string.IsNullOrWhiteSpace(external))
        {
            BaseUrl = external.TrimEnd('/');

            return;
        }

        server = await FakeProviderServer.StartAsync(Map);
        BaseUrl = server.BaseAddress.ToString().TrimEnd('/');
    }

    public async Task DisposeAsync()
    {
        if (server is not null)
            await server.DisposeAsync();
    }

    public OpenAiRecruitmentAi CreateAi(string model = "success")
    {
        var client = new ChatClient(
            model,
            new ApiKeyCredential("test-key-not-a-real-secret"),
            new OpenAIClientOptions
            {
                Endpoint = new Uri(BaseUrl + "/v1"),
                RetryPolicy = new ClientRetryPolicy(0),
                NetworkTimeout = model == "timeout" ? TimeSpan.FromMilliseconds(100) : TimeSpan.FromSeconds(10)
            });

        return new OpenAiRecruitmentAi(new OpenAiCompletionClient(client));
    }

    public async Task<JsonArray> RequestsAsync()
    {
        using var http = new HttpClient();

        return (await http.GetFromJsonAsync<JsonArray>(BaseUrl + "/requests"))!;
    }

    private void Map(WebApplication app)
    {
        app.MapGet(
            "/requests",
            () =>
            {
                lock (requests)
                    return Results.Json(requests.ToArray());
            });
        app.MapPost("/v1/chat/completions", CompleteAsync);
    }

    private async Task CompleteAsync(HttpContext context)
    {
        var input = (await context.Request.ReadFromJsonAsync<JsonNode>())!;
        lock (requests)
            requests.Add(input);
        var model = input["model"]!.ToString();
        if (model == "timeout")
            await Task.Delay(1500);
        if (model is "error401" or "error429" or "error500")
        {
            context.Response.StatusCode = int.Parse(model[5..]);
            await context.Response.WriteAsJsonAsync(new { error = new { message = "private upstream details", type = "api_error", code = "test_error" } });

            return;
        }

        var content = model switch
        {
            "malformed" => "not-json",
            "missing" => "{\"reason\":\"Missing required fields\"}",
            "invalid-enum" => "{\"interest\":\"InventedStatus\",\"confidence\":0.99,\"reason\":\"Invalid enum\"}",
            _ => input["response_format"]!["json_schema"]!["name"]!.ToString() switch
            {
                "profile_assessment" => "{\"meetsRequiredCriteria\":true,\"score\":0.95,\"reason\":\"Relevant C# experience\"}",
                "introduction" => "{\"text\":\"Hello, are you interested in this role?\"}",
                _ => "{\"interest\":\"Interested\",\"confidence\":0.99,\"reason\":\"Explicit interest\"}"
            }
        };
        await context.Response.WriteAsJsonAsync(
            new
            {
                id = "chatcmpl-test", @object = "chat.completion", created = 1730000000, model,
                choices = new[] { new { index = 0, message = new { role = "assistant", content, refusal = model == "refused" ? "Cannot comply" : null }, finish_reason = model == "truncated" ? "length" : "stop" } },
                usage = new { prompt_tokens = 10, completion_tokens = 10, total_tokens = 20 }
            });
    }
}