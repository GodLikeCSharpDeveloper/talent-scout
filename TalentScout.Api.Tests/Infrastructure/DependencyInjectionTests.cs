using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TalentScout.Api.Features.Pipeline;

namespace TalentScout.Api.Tests.Infrastructure;

public sealed class DependencyInjectionTests(DatabaseFixture database) : ApiTestBase(database)
{
    [Fact]
    public async Task Screening_sending_and_reply_workers_are_registered_as_hosted_services()
    {
        // Arrange
        await using var app = CreateApi();
        using var client = await app.StartAsync();

        // Act
        var services = app.Services.GetServices<IHostedService>().ToList();

        // Assert
        Assert.Contains(services, x => x is ProfileScreeningWorker);
        Assert.Contains(services, x => x is MessageSendingWorker);
        Assert.Contains(services, x => x is ReplyAnalysisWorker);
    }
}