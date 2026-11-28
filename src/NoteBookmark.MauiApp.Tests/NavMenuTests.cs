using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NoteBookmark.MauiApp.Tests.Components.Layout;

namespace NoteBookmark.MauiApp.Tests;

public sealed class NavMenuTests : BunitContext
{
    public NavMenuTests()
    {
        Services.AddFluentUIComponents();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void NavMenu_IsCollapsedByDefault()
    {
        var cut = Render<NavMenu>();

        var fluentNavMenu = cut.FindComponent<FluentNavMenu>();
        fluentNavMenu.Instance.Expanded.Should().BeFalse();
        cut.Find(".nav-menu-wrapper").ClassList.Should().Contain("collapsed");
    }

    [Fact]
    public void NavMenu_ExpandsWhenMobileHamburgerToggledOpen()
    {
        var cut = Render<NavMenu>();

        var hamburgerButton = cut.Find("#hamburger-button");
        hamburgerButton.Click();

        var fluentNavMenu = cut.FindComponent<FluentNavMenu>();
        fluentNavMenu.Instance.Expanded.Should().BeTrue();
        cut.Find(".nav-menu-wrapper").ClassList.Should().Contain("open");
    }
}
