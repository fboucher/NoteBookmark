using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using Icons = Microsoft.FluentUI.AspNetCore.Components.Icons;
using Moq;
using NoteBookmark.BlazorApp.Tests.Helpers;
using NoteBookmark.Domain;
using NoteBookmark.SharedUI;
using NoteBookmark.SharedUI.Components.Pages;

namespace NoteBookmark.BlazorApp.Tests.Tests;

/// <summary>
/// Tests for the Summaries page in NoteBookmark.SharedUI.
/// </summary>
public sealed class SummariesTests : BunitContext
{
    private readonly Mock<IDataService> _dataServiceMock;
    private readonly Mock<IUrlLauncher> _urlLauncherMock;

    private static List<Summary> SampleSummaries() =>
    [
        new Summary
        {
            PartitionKey = "summary",
            RowKey = "257",
            Title = "Weekly Reading Notes #257",
            PublishedURL = "https://example.com/notes-257",
            Timestamp = new DateTimeOffset(2025, 11, 20, 0, 0, 0, TimeSpan.Zero)
        },
        new Summary
        {
            PartitionKey = "summary",
            RowKey = "258",
            Title = "Draft Reading Notes #258",
            PublishedURL = null,
            Timestamp = new DateTimeOffset(2025, 11, 27, 0, 0, 0, TimeSpan.Zero)
        }
    ];

    public SummariesTests()
    {
        this.AddFluentUI();
        this.AddAuthorization().SetAuthorized("testuser");

        _dataServiceMock = new Mock<IDataService>();
        _dataServiceMock.Setup(s => s.GetSummaries()).ReturnsAsync(SampleSummaries());

        _urlLauncherMock = new Mock<IUrlLauncher>();

        Services.AddSingleton(_dataServiceMock.Object);
        Services.AddSingleton(_urlLauncherMock.Object);
    }

    [Fact]
    public void Summaries_DataGrid_UsesMediumRowSize()
    {
        var cut = Render<Summaries>();

        var grid = cut.FindComponent<FluentDataGrid<Summary>>();
        grid.Instance.RowSize.Should().Be(DataGridRowSize.Medium);
    }

    [Fact]
    public void Summaries_RendersSummaryTitles()
    {
        var cut = Render<Summaries>();

        cut.Markup.Should().Contain("Weekly Reading Notes #257");
        cut.Markup.Should().Contain("Draft Reading Notes #258");
    }

    [Fact]
    public void Summaries_RendersEmptyState_WhenNoSummariesReturned()
    {
        _dataServiceMock.Setup(s => s.GetSummaries()).ReturnsAsync([]);

        var cut = Render<Summaries>();

        cut.Markup.Should().Contain("Nothing to see here");
    }

    [Fact]
    public void Summaries_ClickEditButton_NavigatesToSummaryEditor()
    {
        _dataServiceMock.Setup(s => s.GetSummaries()).ReturnsAsync([
            new Summary
            {
                PartitionKey = "summary",
                RowKey = "258",
                Title = "Draft Reading Notes #258",
                PublishedURL = null
            }
        ]);

        var cut = Render<Summaries>();
        var nav = Services.GetRequiredService<NavigationManager>();

        var editButton = cut.FindComponents<FluentButton>()
            .Single(b => b.Instance.IconEnd is Icons.Regular.Size20.Edit);
        editButton.Find("fluent-button").Click();

        nav.Uri.Should().EndWith("/summaryeditor/258");
    }

    [Fact]
    public void Summaries_ClickOpenButton_LaunchesPublishedUrl()
    {
        _dataServiceMock.Setup(s => s.GetSummaries()).ReturnsAsync([
            new Summary
            {
                PartitionKey = "summary",
                RowKey = "257",
                Title = "Weekly Reading Notes #257",
                PublishedURL = "https://example.com/notes-257"
            }
        ]);

        var cut = Render<Summaries>();

        var openButton = cut.FindComponents<FluentButton>()
            .Single(b => b.Instance.IconEnd is Icons.Regular.Size20.Open);
        openButton.Find("fluent-button").Click();

        _urlLauncherMock.Verify(u => u.OpenUrlAsync("https://example.com/notes-257"), Times.Once);
    }
}
