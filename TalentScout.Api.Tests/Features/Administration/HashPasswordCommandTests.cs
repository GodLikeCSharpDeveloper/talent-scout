using TalentScout.Api.Features.Administration;

namespace TalentScout.Api.Tests.Features.Administration;

public sealed class HashPasswordCommandTests
{
    [Fact]
    public void Command_prints_a_hash_of_the_password_from_input()
    {
        // Arrange
        var output = new StringWriter();

        // Act
        var code = HashPasswordCommand.Run(new StringReader("correct horse battery staple\n"), output, new StringWriter(), interactive: false);

        // Assert
        Assert.Equal(0, code);
        Assert.True(AdminPasswordHasher.Verify("correct horse battery staple", output.ToString().Trim()));
    }

    [Fact]
    public void Command_rejects_a_short_password()
    {
        // Arrange
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        var code = HashPasswordCommand.Run(new StringReader("short\n"), output, error, interactive: false);

        // Assert
        Assert.Equal(1, code);
        Assert.Empty(output.ToString());
        Assert.Contains("at least 12", error.ToString());
    }
}