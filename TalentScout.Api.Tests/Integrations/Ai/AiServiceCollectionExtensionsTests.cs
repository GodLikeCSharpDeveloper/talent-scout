using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TalentScout.Api.Integrations.Ai;
using TalentScout.Api.Integrations.Ai.Abstractions;
using TalentScout.Api.Integrations.Ai.Providers.Disabled;
using TalentScout.Api.Integrations.Ai.Providers.OpenAi;

namespace TalentScout.Api.Tests.Integrations.Ai;

public sealed class AiServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData("", typeof(DisabledRecruitmentAi))]
    [InlineData("test-key", typeof(OpenAiRecruitmentAi))]
    public void Api_key_selects_the_adapter_without_a_provider_switch(string key, Type expected)
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Ai:ApiKey"] = key }).Build();
        using var services = new ServiceCollection().AddAiIntegration(configuration).BuildServiceProvider();
        using var scope = services.CreateScope();

        // Act
        var ai = scope.ServiceProvider.GetRequiredService<IRecruitmentAi>();

        // Assert
        Assert.IsType(expected, ai);
    }
}