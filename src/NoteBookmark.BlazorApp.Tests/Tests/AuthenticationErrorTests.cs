using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NoteBookmark.BlazorApp.Authentication;
using NoteBookmark.BlazorApp.Components.Pages;
using NoteBookmark.BlazorApp.Tests.Helpers;

namespace NoteBookmark.BlazorApp.Tests.Tests;

public sealed class AuthenticationErrorTests : BunitContext
{
    public AuthenticationErrorTests()
    {
        this.AddFluentUI();
    }

    private void NavigateToError(string reason, string returnUrl)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(AuthenticationEndpointHandlers.BuildErrorRedirectUrl(reason, returnUrl));
    }

    [Fact]
    public void AuthenticationError_WhenNotConfigured_ShowsConfigurationGuidanceAndDocReference()
    {
        NavigateToError(AuthenticationErrorReasons.NotConfigured, "/posts");

        var cut = Render<AuthenticationError>();

        cut.Markup.Should().Contain("Authentication Is Not Configured");
        cut.Markup.Should().Contain("docs/keycloak-setup.md");
        cut.Markup.Should().Contain("aspire run src/NoteBookmark.AppHost");
        cut.Markup.Should().Contain("/authentication/login?returnUrl=%2Fposts");
    }

    [Fact]
    public void AuthenticationError_WhenUnreachable_ShowsRetryGuidanceAndDocReference()
    {
        NavigateToError(AuthenticationErrorReasons.Unreachable, "/feeds");

        var cut = Render<AuthenticationError>();

        cut.Markup.Should().Contain("Authentication Server Unreachable");
        cut.Markup.Should().Contain("Try Again");
        cut.Markup.Should().Contain("docs/keycloak-setup.md");
        cut.Markup.Should().Contain("/authentication/login?returnUrl=%2Ffeeds");
    }

    [Fact]
    public void AuthenticationError_SanitizesUnsafeReturnUrlInRetryLink()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/authentication/error?reason=unreachable&returnUrl=https%3A%2F%2Fevil.example.com%2Fphish");

        var cut = Render<AuthenticationError>();

        cut.Markup.Should().Contain("/authentication/login?returnUrl=%2F");
        cut.Markup.Should().NotContain("evil.example.com");
    }
}
