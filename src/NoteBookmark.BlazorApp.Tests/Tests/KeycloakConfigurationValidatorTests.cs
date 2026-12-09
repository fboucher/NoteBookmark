using Microsoft.Extensions.Configuration;
using NoteBookmark.BlazorApp.Authentication;

namespace NoteBookmark.BlazorApp.Tests.Tests;

public sealed class KeycloakConfigurationValidatorTests
{
    private static IConfiguration BuildConfig(Dictionary<string, string?> values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

    [Fact]
    public void Validate_WhenAllSettingsMissing_ReturnsInvalidWithAllKeys()
    {
        var config = BuildConfig(new Dictionary<string, string?>());

        var result = KeycloakConfigurationValidator.Validate(config);

        result.IsValid.Should().BeFalse();
        result.MissingOrInvalidKeys.Should().BeEquivalentTo(
            KeycloakConfigurationValidator.AuthorityKey,
            KeycloakConfigurationValidator.ClientIdKey,
            KeycloakConfigurationValidator.ClientSecretKey);
        result.ErrorMessage.Should().Contain("docs/keycloak-setup.md");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("KEY_HERE")]
    [InlineData("key_here")]
    [InlineData("  KEY_HERE  ")]
    public void Validate_WhenClientSecretIsMissingOrPlaceholder_ReturnsInvalid(string? secret)
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            [KeycloakConfigurationValidator.AuthorityKey] = "http://localhost:8080/realms/notebookmark",
            [KeycloakConfigurationValidator.ClientIdKey] = "notebookmark",
            [KeycloakConfigurationValidator.ClientSecretKey] = secret
        });

        var result = KeycloakConfigurationValidator.Validate(config);

        result.IsValid.Should().BeFalse();
        result.MissingOrInvalidKeys.Should().ContainSingle()
            .Which.Should().Be(KeycloakConfigurationValidator.ClientSecretKey);
    }

    [Theory]
    [InlineData("not-a-uri")]
    [InlineData("/realms/notebookmark")]
    [InlineData("ftp://localhost:8080/realms/notebookmark")]
    [InlineData("KEY_HERE")]
    public void Validate_WhenAuthorityIsNotValidHttpOrHttpsUri_ReturnsInvalid(string authority)
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            [KeycloakConfigurationValidator.AuthorityKey] = authority,
            [KeycloakConfigurationValidator.ClientIdKey] = "notebookmark",
            [KeycloakConfigurationValidator.ClientSecretKey] = "dev-notebookmark-secret"
        });

        var result = KeycloakConfigurationValidator.Validate(config);

        result.IsValid.Should().BeFalse();
        result.MissingOrInvalidKeys.Should().ContainSingle()
            .Which.Should().Be(KeycloakConfigurationValidator.AuthorityKey);
    }

    [Theory]
    [InlineData("http://localhost:8080/realms/notebookmark")]
    [InlineData("https://auth.example.com/realms/notebookmark")]
    public void Validate_WhenAllSettingsValid_ReturnsValid(string authority)
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            [KeycloakConfigurationValidator.AuthorityKey] = authority,
            [KeycloakConfigurationValidator.ClientIdKey] = "notebookmark",
            [KeycloakConfigurationValidator.ClientSecretKey] = "dev-notebookmark-secret"
        });

        var result = KeycloakConfigurationValidator.Validate(config);

        result.IsValid.Should().BeTrue();
        result.MissingOrInvalidKeys.Should().BeEmpty();
        result.ErrorMessage.Should().BeNull();
        result.Authority.Should().Be(authority);
        result.ClientId.Should().Be("notebookmark");
    }
}
