using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Api;
using TalentScout.Api.Integrations.LinkedIn.Providers.Unipile.Models;
using TalentScout.Api.Shared;

namespace TalentScout.Api.Tests.Integrations.LinkedIn.Providers.Unipile.Api;

public sealed class UnipilePaginationTests
{
    [Fact]
    public async Task Repeated_cursor_fails_instead_of_applying_an_incomplete_snapshot()
    {
        // Arrange
        var calls = 0;

        // Act
        var exception = await Record.ExceptionAsync(() => UnipilePagination.ReadAllAsync(
            (_, _) =>
            {
                calls++;

                return Task.FromResult(new UnipilePage<int>([1], "repeated"));
            },
            CancellationToken.None));

        // Assert
        Assert.Equal(502, Assert.IsType<ApiException>(exception).Status);
        Assert.Equal(2, calls);
    }
}