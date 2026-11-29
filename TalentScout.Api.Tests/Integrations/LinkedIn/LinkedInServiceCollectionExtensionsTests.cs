using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TalentScout.Api.Integrations.LinkedIn;
using TalentScout.Api.Integrations.LinkedIn.Options;

namespace TalentScout.Api.Tests.Integrations.LinkedIn;

public sealed class LinkedInServiceCollectionExtensionsTests
{
    [Fact]
    public void Test_profile_identifier_is_accepted_in_development()
    {
        // Arrange
        using var provider = BuildProvider("Development", "friend-public-id");
        var options = provider.GetRequiredService<IOptions<UnipileLinkedInOptions>>();

        // Act
        var identifier = options.Value.TestProfileIdentifier;

        // Assert
        Assert.Equal("friend-public-id", identifier);
    }

    [Theory]
    [InlineData("Production", "friend-public-id")]
    [InlineData("Development", "https://www.linkedin.com/in/friend-public-id")]
    public void Test_profile_identifier_is_rejected_outside_development_or_as_a_URL(string environment, string identifier)
    {
        // Arrange
        using var provider = BuildProvider(environment, identifier);
        var options = provider.GetRequiredService<IOptions<UnipileLinkedInOptions>>();

        // Act
        var exception = Record.Exception(() => options.Value);

        // Assert
        Assert.IsType<OptionsValidationException>(exception);
    }

    private static ServiceProvider BuildProvider(string environment, string identifier)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestEnvironment { EnvironmentName = environment });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["UnipileLinkedIn:TestProfileIdentifier"] = identifier
            }).Build();
        services.AddLinkedInIntegration(configuration);

        return services.BuildServiceProvider();
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}