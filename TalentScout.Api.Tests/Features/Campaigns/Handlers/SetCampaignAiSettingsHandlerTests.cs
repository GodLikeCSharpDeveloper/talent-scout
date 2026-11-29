using System.Net;
using System.Net.Http.Json;

namespace TalentScout.Api.Tests.Features.Campaigns.Handlers;

public sealed class SetCampaignAiSettingsHandlerTests(DatabaseFixture database) : ApiTestBase(database)
{
    private const string Prompt = "Пиши коротко українською.";
    private const string UpdatedPrompt = "Аналізуй тільки явний інтерес.";

    [Fact]
    public async Task Prompt_is_trimmed_and_persisted()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);

        // Act
        var changed = await JsonAsync(await PutPromptAsync(client, campaign, " " + Prompt + " "));

        // Assert
        Assert.Equal(Prompt, changed["systemPrompt"]!.ToString());
        var saved = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}"));
        Assert.Equal(Prompt, saved["systemPrompt"]!.ToString());
    }

    [Fact]
    public async Task Prompt_is_used_for_profile_screening()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        (await PutPromptAsync(client, campaign, Prompt)).EnsureSuccessStatusCode();

        // Act
        await ScreenProfileAsync(client, enrollment);

        // Assert
        Assert.Equal(Prompt, app.Ai.LastVacancy!.SystemPrompt);
    }

    [Fact]
    public async Task Updated_prompt_is_used_for_the_introduction_without_restart()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        (await PutPromptAsync(client, campaign, Prompt)).EnsureSuccessStatusCode();
        await ScreenProfileAsync(client, enrollment);
        (await PutPromptAsync(client, campaign, UpdatedPrompt)).EnsureSuccessStatusCode();

        // Act
        await SendIntroductionAsync(client, enrollment);

        // Assert
        Assert.Equal(UpdatedPrompt, app.Ai.LastVacancy!.SystemPrompt);
    }

    [Fact]
    public async Task Updated_prompt_is_used_for_reply_analysis_without_restart()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, enrollment) = await SetupAsync(client);
        (await PutPromptAsync(client, campaign, Prompt)).EnsureSuccessStatusCode();
        await client.ReceiveReplyToIntroductionAsync(enrollment);
        (await PutPromptAsync(client, campaign, UpdatedPrompt)).EnsureSuccessStatusCode();

        // Act
        await AnalyzeReplyAsync(client, enrollment);

        // Assert
        Assert.Equal(UpdatedPrompt, app.Ai.LastVacancy!.SystemPrompt);
    }

    [Fact]
    public async Task Prompt_can_be_cleared()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        (await PutPromptAsync(client, campaign, UpdatedPrompt)).EnsureSuccessStatusCode();

        // Act
        (await PutPromptAsync(client, campaign, "")).EnsureSuccessStatusCode();

        // Assert
        var saved = await JsonAsync(await client.GetAsync($"/api/campaigns/{campaign}"));
        Assert.Equal("", saved["systemPrompt"]!.ToString());
    }

    [Theory]
    [InlineData(20001)]
    [InlineData(null)]
    public async Task Missing_or_too_long_prompt_is_rejected(int? length)
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        var prompt = length is null ? null : new string('x', length.Value);

        // Act
        var response = await PutPromptAsync(client, campaign, prompt);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_campaign_is_not_found()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var response = await PutPromptAsync(client, Guid.NewGuid(), "Test");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Stopped_campaign_prompt_cannot_be_changed()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();
        var (campaign, _) = await SetupAsync(client);
        await client.SetCampaignStatusAsync(campaign, "Stopped");

        // Act
        var response = await PutPromptAsync(client, campaign, "Test");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private static Task<HttpResponseMessage> PutPromptAsync(HttpClient client, Guid campaign, string? systemPrompt)
    {
        return client.PutAsJsonAsync($"/api/campaigns/{campaign}/ai-settings", new { systemPrompt });
    }
}