using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TalentScout.Api.Integrations.Ai.Abstractions;
using TalentScout.Api.Integrations.LinkedIn.Abstractions;
using TalentScout.Data.Entities;
using TalentScout.Data.Persistence;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class TestApi(string connectionString, Action<IServiceCollection>? configure = null) : WebApplicationFactory<Program>
{
    public const string ApiKey = "integration-tests-only-key-32-characters";
    public TestLinkedIn LinkedIn { get; } = new();
    public TestAi Ai { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.UseSetting("Security:ApiKey", ApiKey);
        builder.UseSetting("Security:AllowLegacyApiKey", "true");
        builder.UseSetting("Pipeline:WorkerEnabled", "false");
        builder.UseSetting("Administration:Login", TestConstants.AdminLogin);
        builder.UseSetting("Administration:PasswordHash", TestConstants.AdminPasswordHash);
        builder.UseSetting("Calendly:WebhookSigningKey", "calendly-tests-signing-key-32-characters");
        builder.UseSetting("Calendly:WebhookUrl", "");
        builder.UseSetting("UnipileLinkedIn:Provider", "Unipile");
        builder.UseSetting("UnipileLinkedIn:BaseUrl", "https://unipile.invalid");
        builder.UseSetting("UnipileLinkedIn:ApiKey", "test-provider-key");
        builder.UseSetting("UnipileLinkedIn:WebhookSecret", "test-webhook-secret-32-characters-only");
        builder.UseSetting("UnipileLinkedIn:WebhookUrl", "https://talentscout.invalid/api/webhooks/unipile");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ILinkedInGateway>();
            services.RemoveAll<ILinkedInProfiles>();
            services.RemoveAll<ILinkedInContacts>();
            services.RemoveAll<ILinkedInConversations>();
            services.RemoveAll<ILinkedInSynchronization>();
            services.RemoveAll<ILinkedInSearchParameters>();
            services.RemoveAll<ILinkedInAdministration>();
            services.RemoveAll<IRecruitmentAi>();
            services.AddSingleton<ILinkedInGateway>(LinkedIn);
            services.AddSingleton<ILinkedInProfiles>(LinkedIn);
            services.AddSingleton<ILinkedInContacts>(LinkedIn);
            services.AddSingleton<ILinkedInConversations>(LinkedIn);
            services.AddSingleton<ILinkedInSynchronization>(LinkedIn);
            services.AddSingleton<ILinkedInSearchParameters>(LinkedIn);
            services.AddSingleton<ILinkedInAdministration>(new TestLinkedInAdministration());
            services.AddSingleton<IRecruitmentAi>(Ai);
            configure?.Invoke(services);
        });
    }

    public async Task<HttpClient> StartAsync()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!await db.IntegrationConnections.AnyAsync(x => x.Provider == IntegrationProvider.LinkedIn && x.ExternalId == "test-account"))
        {
            db.IntegrationConnections.Add(new IntegrationConnection { Provider = IntegrationProvider.LinkedIn, ExternalId = "test-account", Name = "Test LinkedIn" });
            db.IntegrationConnections.Add(new IntegrationConnection { Provider = IntegrationProvider.Calendly, ExternalId = "https://api.calendly.com/users/test", Name = "Test Calendly", SchedulingUrl = "https://calendly.com/test" });
            await db.SaveChangesAsync();
        }

        return client;
    }

    public async Task ClearSendDelayAsync(Guid campaignId)
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Campaigns.Where(x => x.Id == campaignId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextOutboundAt, (DateTimeOffset?)null));
    }
}