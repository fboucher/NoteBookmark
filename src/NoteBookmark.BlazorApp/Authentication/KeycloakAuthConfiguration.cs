using Microsoft.Extensions.Configuration;

namespace NoteBookmark.BlazorApp.Authentication;

public sealed record KeycloakConfigurationValidationResult(
    bool IsValid,
    string? Authority,
    string? ClientId,
    IReadOnlyList<string> MissingOrInvalidKeys,
    string? ErrorMessage);

public static class KeycloakConfigurationValidator
{
    public const string AuthorityKey = "Keycloak:Authority";
    public const string ClientIdKey = "Keycloak:ClientId";
    public const string ClientSecretKey = "Keycloak:ClientSecret";
    public const string PlaceholderValue = "KEY_HERE";

    public static bool IsMissingOrPlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return string.Equals(value.Trim(), PlaceholderValue, StringComparison.OrdinalIgnoreCase);
    }

    public static KeycloakConfigurationValidationResult Validate(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var authority = configuration[AuthorityKey]?.Trim();
        var clientId = configuration[ClientIdKey]?.Trim();
        var clientSecret = configuration[ClientSecretKey]?.Trim();

        var missingOrInvalid = new List<string>();

        if (IsMissingOrPlaceholder(authority) ||
            !Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri) ||
            (authorityUri.Scheme != Uri.UriSchemeHttp && authorityUri.Scheme != Uri.UriSchemeHttps))
        {
            missingOrInvalid.Add(AuthorityKey);
        }

        if (IsMissingOrPlaceholder(clientId))
        {
            missingOrInvalid.Add(ClientIdKey);
        }

        if (IsMissingOrPlaceholder(clientSecret))
        {
            missingOrInvalid.Add(ClientSecretKey);
        }

        if (missingOrInvalid.Count > 0)
        {
            var keysList = string.Join(", ", missingOrInvalid);
            var errorMessage =
                $"Keycloak authentication is not fully configured. Missing or invalid settings: {keysList}. " +
                "For local development, run via Aspire (aspire run src/NoteBookmark.AppHost) or configure user secrets. " +
                "See docs/keycloak-setup.md for setup instructions.";

            return new KeycloakConfigurationValidationResult(
                IsValid: false,
                Authority: authority,
                ClientId: clientId,
                MissingOrInvalidKeys: missingOrInvalid,
                ErrorMessage: errorMessage);
        }

        return new KeycloakConfigurationValidationResult(
            IsValid: true,
            Authority: authority,
            ClientId: clientId,
            MissingOrInvalidKeys: Array.Empty<string>(),
            ErrorMessage: null);
    }
}
