using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RPGCharacterManager.Core.Abstractions.Presentation;
using RPGCharacterManager.Core.Models.Shell;
using RPGCharacterManager.UI.Documents;
using RPGCharacterManager.UI.Services;
using RPGCharacterManager.UI.ViewModels.Documents;

namespace RPGCharacterManager.Tests.Shared;

/// <summary>
/// Новая вкладка с плитками разделов.
/// </summary>
public sealed class NewTabTests
{
    [Fact]
    public async Task Tile_OpensSectionInPlaceOfItsTab()
    {
        var (navigation, dialogs) = Create();
        await navigation.OpenAsync("second");
        var tab = await OpenNewTabAsync(navigation);
        await OpenNewTabAsync(navigation);

        await tab.OpenCommand.ExecuteAsync(Tile(tab, "first"));

        Assert.Equal(["second", "first", DocumentIds.NewTab], navigation.Documents.Select(item => item.DocumentId));
        Assert.Equal("first", navigation.ActiveDocument!.DocumentId);
        Assert.Equal(0, dialogs.ErrorCount);
    }

    [Fact]
    public async Task Tile_OfOpenSection_ShowsItsTabInsteadOfSecondCopy()
    {
        var (navigation, _) = Create();
        var existing = await navigation.OpenAsync("first");
        await navigation.OpenAsync("second");
        var tab = await OpenNewTabAsync(navigation);

        await tab.OpenCommand.ExecuteAsync(Tile(tab, "first"));

        Assert.Equal(["first", "second"], navigation.Documents.Select(item => item.DocumentId));
        Assert.Same(existing, navigation.ActiveDocument);
    }

    [Fact]
    public async Task Tile_OfBrokenSection_KeepsTabAndReportsError()
    {
        var (navigation, dialogs) = Create();
        var tab = await OpenNewTabAsync(navigation);

        await tab.OpenCommand.ExecuteAsync(Tile(tab, "missing"));

        Assert.Same(tab, Assert.Single(navigation.Documents));
        Assert.Equal(1, dialogs.ErrorCount);
    }

    [Fact]
    public async Task Tiles_FollowDeclaredOrder()
    {
        var (navigation, _) = Create();
        var tab = await OpenNewTabAsync(navigation);

        Assert.Equal(["first", "second", "missing"], tab.Tiles.Select(tile => tile.DocumentId));
    }

    private static UI.ViewModels.Shell.NavigationItemViewModel Tile(NewTabViewModel tab, string id) =>
        tab.Tiles.Single(tile => tile.DocumentId == id);

    private static async Task<NewTabViewModel> OpenNewTabAsync(NavigationService navigation) =>
        (NewTabViewModel)await navigation.OpenAsync(DocumentIds.NewTab, Guid.NewGuid());

    private static (NavigationService Navigation, CountingDialogs Dialogs) Create()
    {
        var dialogs = new CountingDialogs();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IDialogService>(dialogs);
        services.AddSingleton<IShellContributor, Sections>();
        services.AddSingleton<IDocumentDescriptor>(new DocumentDescriptor<FirstSection>("first", "Первый"));
        services.AddSingleton<IDocumentDescriptor>(new DocumentDescriptor<SecondSection>("second", "Второй"));
        services.AddSingleton<IDocumentDescriptor>(new DocumentDescriptor<NewTabViewModel>(
            DocumentIds.NewTab,
            "Новая вкладка",
            allowMultipleInstances: true));
        services.AddSingleton<NavigationService>();
        services.AddSingleton<INavigationService>(provider => provider.GetRequiredService<NavigationService>());

        return (services.BuildServiceProvider().GetRequiredService<NavigationService>(), dialogs);
    }

    private sealed class FirstSection() : DocumentViewModelBase("first", "Первый");

    private sealed class SecondSection() : DocumentViewModelBase("second", "Второй");

    private sealed class Sections : IShellContributor
    {
        public int Order => 0;

        public IEnumerable<NavigationItemContribution> GetNavigationItems() =>
        [
            new("nav.missing", "Сломанный", "missing") { Order = 3 },
            new("nav.second", "Второй", "second") { Order = 2 },
            new("nav.first", "Первый", "first") { Order = 1 },
        ];
    }

    private sealed class CountingDialogs : IDialogService
    {
        public int ErrorCount { get; private set; }

        public Task ShowInformationAsync(string title, string message) => Task.CompletedTask;

        public Task ShowErrorAsync(string title, string message, string? details = null)
        {
            ErrorCount++;

            return Task.CompletedTask;
        }

        public Task<bool> ShowConfirmationAsync(string title, string message) => Task.FromResult(true);
    }
}
