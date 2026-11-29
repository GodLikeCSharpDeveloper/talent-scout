using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class WorkspaceHubClient : IAsyncDisposable
{
    private const char RecordSeparator = '\u001e';
    private readonly byte[] buffer = new byte[16_384];
    private readonly CancellationTokenSource deadline;
    private readonly WebSocket socket;

    private WorkspaceHubClient(WebSocket socket, CancellationTokenSource deadline)
    {
        this.socket = socket;
        this.deadline = deadline;
    }

    public string Frames { get; private set; } = "";

    public ValueTask DisposeAsync()
    {
        socket.Dispose();
        deadline.Dispose();

        return ValueTask.CompletedTask;
    }

    public static async Task<WorkspaceHubClient> ConnectAsync(TestApi app, HttpClient client)
    {
        var ticket = await (await client.PostAsync("/api/realtime/ticket", null)).ReadJsonAsync();
        var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uri = new Uri("ws://localhost/hubs/workspace?access_token=" + Uri.EscapeDataString(ticket["ticket"]!.ToString()));
        var socket = await app.Server.CreateWebSocketClient().ConnectAsync(uri, deadline.Token);
        var hub = new WorkspaceHubClient(socket, deadline);
        await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}" + RecordSeparator), WebSocketMessageType.Text, true, deadline.Token);
        await socket.ReceiveAsync(hub.buffer, deadline.Token);

        return hub;
    }

    public async Task<IReadOnlyList<JsonNode>> WaitForAsync(string target)
    {
        while (!Frames.Contains(target))
        {
            var received = await socket.ReceiveAsync(buffer, deadline.Token);
            Frames += Encoding.UTF8.GetString(buffer, 0, received.Count);
        }

        return Frames.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(frame => JsonNode.Parse(frame)!)
            .Where(frame => frame["target"]?.ToString() == target)
            .ToList();
    }
}