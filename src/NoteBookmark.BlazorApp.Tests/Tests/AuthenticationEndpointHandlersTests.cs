using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NoteBookmark.BlazorApp.Authentication;

namespace NoteBookmark.BlazorApp.Tests.Tests;

public sealed class AuthenticationEndpointHandlersTests
{
    private static IConfiguration BuildValidConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [KeycloakConfigurationValidator.AuthorityKey] = "http://localhost:8080/realms/notebookmark",
                [KeycloakConfigurationValidator.ClientIdKey] = "notebookmark",
                [KeycloakConfigurationValidator.ClientSecretKey] = "dev-notebookmark-secret"
            })
            .Build();

    private static IConfiguration BuildPlaceholderConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [KeycloakConfigurationValidator.AuthorityKey] = "http://localhost:8080/realms/notebookmark",
                [KeycloakConfigurationValidator.ClientIdKey] = "notebookmark",
                [KeycloakConfigurationValidator.ClientSecretKey] = "KEY_HERE"
            })
            .Build();

    private static DefaultHttpContext CreateHttpContext(Mock<IAuthenticationService> authServiceMock)
    {
        var services = new ServiceCollection();
        services.AddSingleton(authServiceMock.Object);

        return new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };
    }

    [Theory]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("   ", "/")]
    [InlineData("/posts", "/posts")]
    [InlineData("/posts?filter=unread", "/posts?filter=unread")]
    [InlineData("https://evil.example.com", "/")]
    [InlineData("//evil.example.com", "/")]
    [InlineData("/\\evil.example.com", "/")]
    [InlineData("posts", "/")]
    public void SanitizeReturnUrl_AllowsOnlySafeLocalRelativePaths(string? input, string expected)
    {
        AuthenticationEndpointHandlers.SanitizeReturnUrl(input).Should().Be(expected);
    }

    [Fact]
    public async Task HandleLoginAsync_WhenKeycloakConfigIsPlaceholder_RedirectsToNotConfiguredErrorWithoutChallenging()
    {
        var authServiceMock = new Mock<IAuthenticationService>(MockBehavior.Strict);
        var context = CreateHttpContext(authServiceMock);

        await AuthenticationEndpointHandlers.HandleLoginAsync(
            context,
            BuildPlaceholderConfig(),
            NullLogger.Instance,
            "/posts");

        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString()
            .Should().Be("/authentication/error?reason=not-configured&returnUrl=%2Fposts");
        authServiceMock.Verify(
            s => s.ChallengeAsync(It.IsAny<HttpContext>(), It.IsAny<string?>(), It.IsAny<AuthenticationProperties?>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleLoginAsync_WhenOidcDiscoveryThrowsInvalidOperationException_RedirectsToUnreachableError()
    {
        var authServiceMock = new Mock<IAuthenticationService>();
        authServiceMock
            .Setup(s => s.ChallengeAsync(
                It.IsAny<HttpContext>(),
                OpenIdConnectDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties?>()))
            .ThrowsAsync(new InvalidOperationException("IDX20803: Unable to obtain configuration from: 'http://localhost:8080/realms/notebookmark/.well-known/openid-configuration'."));

        var context = CreateHttpContext(authServiceMock);

        await AuthenticationEndpointHandlers.HandleLoginAsync(
            context,
            BuildValidConfig(),
            NullLogger.Instance,
            "/feeds");

        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString()
            .Should().Be("/authentication/error?reason=unreachable&returnUrl=%2Ffeeds");
    }

    [Fact]
    public async Task HandleLoginAsync_WhenKeycloakThrowsHttpRequestException_RedirectsToUnreachableError()
    {
        var authServiceMock = new Mock<IAuthenticationService>();
        authServiceMock
            .Setup(s => s.ChallengeAsync(
                It.IsAny<HttpContext>(),
                OpenIdConnectDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties?>()))
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        var context = CreateHttpContext(authServiceMock);

        await AuthenticationEndpointHandlers.HandleLoginAsync(
            context,
            BuildValidConfig(),
            NullLogger.Instance,
            null);

        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString()
            .Should().Be("/authentication/error?reason=unreachable&returnUrl=%2F");
    }

    [Fact]
    public async Task HandleLoginAsync_WhenConfiguredAndReachable_ChallengesOpenIdConnectWithSanitizedReturnUrl()
    {
        AuthenticationProperties? capturedProperties = null;
        var authServiceMock = new Mock<IAuthenticationService>();
        authServiceMock
            .Setup(s => s.ChallengeAsync(
                It.IsAny<HttpContext>(),
                OpenIdConnectDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties?>()))
            .Callback<HttpContext, string?, AuthenticationProperties?>((_, _, props) => capturedProperties = props)
            .Returns(Task.CompletedTask);

        var context = CreateHttpContext(authServiceMock);

        await AuthenticationEndpointHandlers.HandleLoginAsync(
            context,
            BuildValidConfig(),
            NullLogger.Instance,
            "/summaries");

        authServiceMock.Verify(
            s => s.ChallengeAsync(context, OpenIdConnectDefaults.AuthenticationScheme, It.IsAny<AuthenticationProperties?>()),
            Times.Once);
        capturedProperties.Should().NotBeNull();
        capturedProperties!.RedirectUri.Should().Be("/summaries");
    }

    [Fact]
    public async Task HandleLogoutAsync_WhenKeycloakUnconfigured_SignsOutCookieAndRedirectsHome()
    {
        var authServiceMock = new Mock<IAuthenticationService>();
        authServiceMock
            .Setup(s => s.SignOutAsync(
                It.IsAny<HttpContext>(),
                CookieAuthenticationDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties?>()))
            .Returns(Task.CompletedTask);

        var context = CreateHttpContext(authServiceMock);

        await AuthenticationEndpointHandlers.HandleLogoutAsync(
            context,
            BuildPlaceholderConfig(),
            NullLogger.Instance);

        authServiceMock.Verify(
            s => s.SignOutAsync(context, CookieAuthenticationDefaults.AuthenticationScheme, It.IsAny<AuthenticationProperties?>()),
            Times.Once);
        authServiceMock.Verify(
            s => s.SignOutAsync(context, OpenIdConnectDefaults.AuthenticationScheme, It.IsAny<AuthenticationProperties?>()),
            Times.Never);
        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString().Should().Be("/");
    }

    [Fact]
    public async Task HandleLogoutAsync_WhenOidcSignOutFails_StillRedirectsHomeGracefully()
    {
        var authServiceMock = new Mock<IAuthenticationService>();
        authServiceMock
            .Setup(s => s.SignOutAsync(
                It.IsAny<HttpContext>(),
                CookieAuthenticationDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties?>()))
            .Returns(Task.CompletedTask);
        authServiceMock
            .Setup(s => s.SignOutAsync(
                It.IsAny<HttpContext>(),
                OpenIdConnectDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties?>()))
            .ThrowsAsync(new HttpRequestException("Keycloak unavailable"));

        var context = CreateHttpContext(authServiceMock);

        await AuthenticationEndpointHandlers.HandleLogoutAsync(
            context,
            BuildValidConfig(),
            NullLogger.Instance);

        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString().Should().Be("/");
    }
}
