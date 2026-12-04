using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace NoteBookmark.BlazorApp.Authentication;

public static class AuthenticationErrorReasons
{
    public const string NotConfigured = "not-configured";
    public const string Unreachable = "unreachable";
    public const string RemoteFailure = "remote-failure";
}

public static class AuthenticationEndpointHandlers
{
    public static string SanitizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
        {
            return "/";
        }

        var trimmed = returnUrl.Trim();
        if (!trimmed.StartsWith('/') || trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("/\\", StringComparison.Ordinal))
        {
            return "/";
        }

        return trimmed;
    }

    public static string BuildErrorRedirectUrl(string reason, string? returnUrl = null)
    {
        var safeReturnUrl = SanitizeReturnUrl(returnUrl);
        return $"/authentication/error?reason={Uri.EscapeDataString(reason)}&returnUrl={Uri.EscapeDataString(safeReturnUrl)}";
    }

    public static async Task HandleLoginAsync(
        HttpContext context,
        IConfiguration configuration,
        ILogger logger,
        string? returnUrl)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);

        var safeReturnUrl = SanitizeReturnUrl(returnUrl);
        var validation = KeycloakConfigurationValidator.Validate(configuration);

        if (!validation.IsValid)
        {
            logger.LogWarning("Login blocked because Keycloak configuration is incomplete: {Message}", validation.ErrorMessage);
            context.Response.Redirect(BuildErrorRedirectUrl(AuthenticationErrorReasons.NotConfigured, safeReturnUrl));
            return;
        }

        var authProperties = new AuthenticationProperties
        {
            RedirectUri = safeReturnUrl
        };

        try
        {
            await context.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme, authProperties);
        }
        catch (Exception ex) when (IsAuthenticationUnavailableException(ex))
        {
            logger.LogError(
                ex,
                "Unable to initiate OpenID Connect login against Keycloak authority '{Authority}'. The server may still be starting up or unreachable.",
                validation.Authority);

            if (!context.Response.HasStarted)
            {
                context.Response.Redirect(BuildErrorRedirectUrl(AuthenticationErrorReasons.Unreachable, safeReturnUrl));
            }
        }
    }

    public static async Task HandleLogoutAsync(
        HttpContext context,
        IConfiguration configuration,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);

        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        var validation = KeycloakConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            logger.LogWarning("Skipping OpenID Connect sign-out because Keycloak configuration is incomplete: {Message}", validation.ErrorMessage);
            if (!context.Response.HasStarted)
            {
                context.Response.Redirect("/");
            }
            return;
        }

        var authProperties = new AuthenticationProperties
        {
            RedirectUri = "/"
        };

        try
        {
            await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme, authProperties);
        }
        catch (Exception ex) when (IsAuthenticationUnavailableException(ex))
        {
            logger.LogWarning(
                ex,
                "Unable to complete OpenID Connect sign-out against Keycloak authority '{Authority}'. Local session cookie was cleared.",
                validation.Authority);

            if (!context.Response.HasStarted)
            {
                context.Response.Redirect("/");
            }
        }
    }

    internal static bool IsAuthenticationUnavailableException(Exception ex)
    {
        return ex is InvalidOperationException
            or HttpRequestException
            or IOException
            or TaskCanceledException
            or TimeoutException;
    }
}
