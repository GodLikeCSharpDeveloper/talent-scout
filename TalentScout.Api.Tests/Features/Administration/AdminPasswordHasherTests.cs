using TalentScout.Api.Features.Administration;

namespace TalentScout.Api.Tests.Features.Administration;

public sealed class AdminPasswordHasherTests
{
    [Fact]
    public void Hash_verifies_only_the_original_password()
    {
        // Arrange
        var hash = AdminPasswordHasher.Hash("correct horse battery staple");

        // Act
        var original = AdminPasswordHasher.Verify("correct horse battery staple", hash);
        var other = AdminPasswordHasher.Verify("correct horse battery stapl", hash);

        // Assert
        Assert.True(original);
        Assert.False(other);
    }

    [Fact]
    public void Same_password_gets_a_new_salt_each_time()
    {
        // Act
        var first = AdminPasswordHasher.Hash("correct horse battery staple");
        var second = AdminPasswordHasher.Hash("correct horse battery staple");

        // Assert
        Assert.NotEqual(first, second);
        Assert.True(AdminPasswordHasher.Verify("correct horse battery staple", second));
    }

    [Fact]
    public void Hash_has_no_characters_that_docker_compose_interpolates()
    {
        // Act
        var hash = AdminPasswordHasher.Hash("correct horse battery staple");

        // Assert
        Assert.StartsWith("pbkdf2-sha256.600000.", hash);
        Assert.DoesNotContain('$', hash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain-password")]
    [InlineData("pbkdf2-sha256.1000.c2FsdHNhbHRzYWx0c2FsdA==.aGFzaGhhc2hoYXNoaGFzaGhhc2hoYXNoaGFzaGhhc2g=")]
    [InlineData("pbkdf2-sha256.600000.not-base64.not-base64")]
    [InlineData("md5.600000.c2FsdHNhbHRzYWx0c2FsdA==.aGFzaGhhc2hoYXNoaGFzaGhhc2hoYXNoaGFzaGhhc2g=")]
    public void Malformed_or_weak_hash_is_invalid_and_never_matches(string encoded)
    {
        // Act
        var valid = AdminPasswordHasher.IsValid(encoded);
        var matches = AdminPasswordHasher.Verify("", encoded);

        // Assert
        Assert.False(valid);
        Assert.False(matches);
    }
}