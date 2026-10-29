using System.Globalization;
using System.Reactive.Linq;
using System.Reflection;
using Cogas.Models;
using Cogas.Services;
using Cogas.ViewModels;
using Xunit;

namespace Cogas.Tests;

public sealed class LibraryPreferencesTests : IDisposable
{
    readonly string _root = Path.Combine(
        Path.GetTempPath(), "cogas-libraryprefs-" + Guid.NewGuid().ToString("N"));

    AppServices Services() => new(_root);
    static LibraryViewModel Library(AppServices services) => new(services, new StartupStatus());

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void NewLibraryKeepsTheExistingDefaults()
    {
        var library = Library(Services());

        Assert.Equal("All Platforms", library.SelectedFilter);
        Assert.Equal("All Genres", library.SelectedGenre);
        Assert.Equal("Title (A → Z)", library.SelectedSort);
        Assert.False(library.InstalledOnly);
        Assert.Equal("", library.SearchText);
        Assert.Equal("Grid", library.ViewMode);
        Assert.Null(library.ActiveCollection);
    }

    [Fact]
    public void ToolbarChoicesSurviveAnImmediateRestart()
    {
        var library = Library(Services());
        library.SelectedFilter = "Owned on 2+ Stores";
        library.SelectedGenre = "Action";
        library.SelectedSort = "Last Played";
        library.InstalledOnly = true;
        library.SearchText = "Portal";
        library.ViewMode = "List";

        // Reopen immediately: saving must not depend on the filter's UI throttle
        // firing, or on a graceful window close.
        var reopened = Library(Services());

        Assert.Equal("Owned on 2+ Stores", reopened.SelectedFilter);
        Assert.Equal("Action", reopened.SelectedGenre);
        Assert.Contains("Action", reopened.GenreOptions);
        Assert.Equal("Last Played", reopened.SelectedSort);
        Assert.True(reopened.InstalledOnly);
        Assert.Equal("Portal", reopened.SearchText);
        Assert.False(reopened.SearchIsEmpty);
        Assert.Equal("List", reopened.ViewMode);
        Assert.True(reopened.IsListView);
    }

    [Fact]
    public void UnknownStaticChoicesFallBackToUsableDefaults()
    {
        var services = Services();
        services.Settings.Set("library.platform", "Removed platform");
        services.Settings.Set("library.sort", "Removed sort");
        services.Settings.Set("library.view_mode", "Removed view");
        services.Settings.Set("library.installed_only", "invalid");
        services.Settings.Set("library.collection", "invalid");

        var library = Library(Services());
        library.ReloadCollections();

        Assert.Equal("All Platforms", library.SelectedFilter);
        Assert.Equal("Title (A → Z)", library.SelectedSort);
        Assert.Equal("Grid", library.ViewMode);
        Assert.False(library.InstalledOnly);
        Assert.Null(library.ActiveCollection);
    }

    [Fact]
    public void TransientNullDropdownSelectionsDoNotErasePreferences()
    {
        var library = Library(Services());
        library.SelectedFilter = "Steam";
        library.SelectedGenre = "RPG";
        library.SelectedSort = "Hours Played (Most)";

        library.SelectedFilter = null!;
        library.SelectedGenre = null!;
        library.SelectedSort = null!;

        var reopened = Library(Services());
        Assert.Equal("Steam", reopened.SelectedFilter);
        Assert.Equal("RPG", reopened.SelectedGenre);
        Assert.Equal("Hours Played (Most)", reopened.SelectedSort);
    }

    [Fact]
    public void CollectionRestoresByIdAfterCollectionsLoadAndSurvivesARename()
    {
        var services = Services();
        var collection = services.Collections.Create("Backlog");
        var library = Library(services);
        library.ReloadCollections();
        library.ActiveCollection = Assert.Single(library.Collections);
        services.Collections.Rename(collection.Id, "Play next");

        var reopened = Library(Services());
        reopened.ReloadCollections();

        Assert.Equal(collection.Id, reopened.ActiveCollection?.Id);
        Assert.Equal("Play next", reopened.ActiveCollectionName);
        Assert.True(Assert.Single(reopened.Collections).IsActive);
    }

    [Fact]
    public void DeletedCollectionDoesNotLeaveAStaleStartupFilter()
    {
        var services = Services();
        var collection = services.Collections.Create("Backlog");
        var library = Library(services);
        library.ReloadCollections();
        library.ActiveCollection = Assert.Single(library.Collections);
        services.Collections.Delete(collection.Id);

        var reopenedServices = Services();
        var reopened = Library(reopenedServices);
        reopened.ReloadCollections();

        Assert.Null(reopened.ActiveCollection);
        Assert.False(reopened.HasActiveCollection);
        Assert.Null(reopenedServices.Settings.Get("library.collection"));
    }

    [Fact]
    public void ClearFiltersAlsoClearsThePendingStartupCollection()
    {
        var services = Services();
        var collection = services.Collections.Create("Backlog");
        services.Settings.Set("library.collection", collection.Id.ToString(CultureInfo.InvariantCulture));
        var library = Library(services);
        library.SelectedFilter = "Steam";
        library.SelectedGenre = "Action";
        library.InstalledOnly = true;
        library.SearchText = "Portal";
        library.SelectedSort = "Last Played";
        library.ViewMode = "Small";

        // Collections have not been published yet, so ActiveCollection is still
        // null even though there is a pending saved collection id.
        library.ClearFiltersCommand.Execute().Subscribe();
        library.ReloadCollections();

        var reopened = Library(Services());
        reopened.ReloadCollections();
        Assert.Null(reopened.ActiveCollection);
        Assert.Equal("All Platforms", reopened.SelectedFilter);
        Assert.Equal("All Genres", reopened.SelectedGenre);
        Assert.False(reopened.InstalledOnly);
        Assert.Equal("", reopened.SearchText);
        Assert.Equal("Last Played", reopened.SelectedSort);
        Assert.Equal("Small", reopened.ViewMode);
    }

    [Fact]
    public void UnavailableGenreIsPreservedWhenMetadataFinishes()
    {
        var services = Services();
        services.Settings.Set("library.genre", "RPG");
        var library = Library(services);

        CompleteGenreLoad(library);

        Assert.Equal("RPG", library.SelectedGenre);
        Assert.Contains("RPG", library.GenreOptions);
        Assert.Contains("RPG", library.FilterText);
        Assert.Equal("RPG", Library(Services()).SelectedGenre);
    }

    [Fact]
    public void ArrivingMetadataReappliesTheRestoredGenreWithoutChangingSelection()
    {
        var services = Services();
        services.Settings.Set("library.genre", "Action");
        var library = Library(services);
        var game = new GameItemViewModel(new LibraryItem
        {
            Title = "Portal",
            Entries = new()
            {
                new GameEntry { Source = GameSource.Steam, SourceId = "400", Title = "Portal", Installed = true },
            },
        });

        // Model the two startup phases without scanning real launchers or making
        // network requests: games are published first, their metadata arrives later.
        typeof(LibraryViewModel).GetField("_all", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(library, new List<GameItemViewModel> { game });
        library.ReloadCollections();
        Assert.Empty(library.Items);
        typeof(GameItemViewModel).GetProperty(nameof(GameItemViewModel.StoreMeta))!
            .SetValue(game, new StoreMetaRow(null, null, 0, false, new[] { "Action" }, null));

        CompleteGenreLoad(library);

        Assert.Equal("Action", library.SelectedGenre);
        Assert.Same(game, Assert.Single(library.Items));
    }

    static void CompleteGenreLoad(LibraryViewModel library) =>
        typeof(LibraryViewModel).GetMethod("RefreshGenreOptions", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(library, null);
}
