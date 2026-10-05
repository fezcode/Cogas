using Avalonia.Threading;
using Cogas.Services;

namespace Cogas.ViewModels;

/// <summary>
/// Cogas's side of the hoswl protocol: builds the menu tree Hisashi shows in its
/// menubar, and runs the matching command when one of the rows is clicked.
///
/// Cogas has no menubar of its own — it navigates from a sidebar — so this is the one
/// place the app is described as a set of menus. Every id here is answered in
/// <see cref="Invoke"/>; nothing else knows the protocol exists.
/// </summary>
public sealed class HisashiMenu : IAsyncDisposable
{
    readonly MainWindowViewModel _vm;
    readonly SettingsService _settings;
    readonly HoswlClient _client;

    public HisashiMenu(MainWindowViewModel vm, SettingsService settings, string version)
    {
        _vm = vm;
        _settings = settings;
        _client = new HoswlClient("com.fezcode.cogas", "Cogas", version);
        _client.Clicked += id => Dispatcher.UIThread.Post(() => Invoke(id));
    }

    public void Start()
    {
        _client.SetEnabled(_settings.HisashiMenubar);
        _client.SetMenus(Build());
        _client.Start();
    }

    /// <summary>Follows the Settings checkbox; the connection itself stays up.</summary>
    public void SetEnabled(bool on) => _client.SetEnabled(on);

    /// <summary>
    /// Resends the tree so the checkmarks — current page, view mode, installed-only —
    /// match what the window shows. Cheap enough that patching single rows is not
    /// worth the bookkeeping.
    /// </summary>
    public void Refresh() => _client.SetMenus(Build());

    List<HoswlNode> Build()
    {
        var page = _vm.SelectedNav?.Name;
        var lib = _vm.Library;
        var hasSelection = lib.Selected != null;

        return new List<HoswlNode>
        {
            HoswlNode.Menu("cogas", "Cogas",
                HoswlNode.Item("cogas.about", "About Cogas"),
                HoswlNode.Separator(),
                HoswlNode.Item("cogas.settings", "Settings", "Ctrl+,"),
                HoswlNode.Item("cogas.data", "Open Data Folder"),
                HoswlNode.Separator(),
                HoswlNode.Item("cogas.quit", "Quit Cogas", "Alt+F4")),

            HoswlNode.Menu("library", "Library",
                HoswlNode.Item("library.rescan", "Rescan Platforms", "F5", enabled: !lib.Busy),
                HoswlNode.Item("library.add", "Add Non-Store Game..."),
                HoswlNode.Separator(),
                HoswlNode.Item("library.launch", "Launch Selected Game", enabled: hasSelection),
                HoswlNode.Item("library.options", "Launch Options...", enabled: hasSelection),
                HoswlNode.Item("library.folder", "Open Install Folder",
                    enabled: lib.Selected?.HasInstallDir == true),
                HoswlNode.Separator(),
                HoswlNode.Item("library.collection", "New Collection..."),
                HoswlNode.Item("library.steamcats", "Import Steam Categories",
                    enabled: lib.CanImportSteamCategories)),

            HoswlNode.Menu("view", "View",
                HoswlNode.Item("view.Library", "Library", check: page == "Library"),
                HoswlNode.Item("view.Store", "Store", check: page == "Store"),
                HoswlNode.Item("view.Deals", "Deals", check: page == "Deals"),
                HoswlNode.Item("view.Wishlist", "Wishlist", check: page == "Wishlist"),
                HoswlNode.Item("view.Storage", "Storage", check: page == "Storage"),
                HoswlNode.Item("view.Settings", "Settings", check: page == "Settings"),
                HoswlNode.Separator(),
                HoswlNode.Item("mode.Grid", "Grid View", check: lib.IsGridView),
                HoswlNode.Item("mode.Small", "Compact View", check: lib.IsSmallView),
                HoswlNode.Item("mode.List", "List View", check: lib.IsListView),
                HoswlNode.Separator(),
                HoswlNode.Item("view.installed", "Installed Only", check: lib.InstalledOnly),
                HoswlNode.Separator(),
                HoswlNode.Item("view.bigpicture", "Big Picture", "F11")),

            HoswlNode.Menu("help", "Help",
                HoswlNode.Item("help.project", "Cogas on GitHub"),
                HoswlNode.Item("help.about", "About Cogas")),
        };
    }

    /// <summary>Runs one menu id on the UI thread, then resends the tree so any
    /// checkmark the command moved is right again.</summary>
    void Invoke(string id)
    {
        var lib = _vm.Library;

        if (id.StartsWith("view.", StringComparison.Ordinal) &&
            _vm.NavItems.FirstOrDefault(n => n.Name == id[5..]) is { } nav)
        {
            _vm.SelectedNav = nav;
            Refresh();
            return;
        }

        if (id.StartsWith("mode.", StringComparison.Ordinal))
        {
            lib.ViewMode = id[5..];
            Refresh();
            return;
        }

        switch (id)
        {
            case "cogas.about": _vm.OpenAboutCommand.Execute().Subscribe(); break;
            case "cogas.settings": _vm.GoToSettings(); break;
            case "cogas.data": Launcher.OpenFolder(_vm.Settings.DataDirectory); break;
            case "cogas.quit": Shutdown(); break;

            case "library.rescan": lib.RescanCommand.Execute().Subscribe(); break;
            case "library.add": lib.AddGameCommand.Execute().Subscribe(); break;
            case "library.launch": lib.LaunchSelected(); break;
            case "library.options":
                if (lib.Selected is { } forOptions)
                    lib.EditLaunchOptionsCommand.Execute(forOptions).Subscribe();
                break;
            case "library.folder": lib.Selected?.OpenFolderCommand.Execute().Subscribe(); break;
            case "library.collection": _vm.NewCollectionCommand.Execute().Subscribe(); break;
            case "library.steamcats": _vm.ImportSteamCategoriesCommand.Execute().Subscribe(); break;

            case "view.installed": lib.InstalledOnly = !lib.InstalledOnly; break;
            case "view.bigpicture": lib.OpenBigPicture(); break;

            case "help.project": _vm.OpenProjectCommand.Execute().Subscribe(); break;
            case "help.about": _vm.OpenAboutCommand.Execute().Subscribe(); break;
        }

        Refresh();
    }

    static void Shutdown()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    public ValueTask DisposeAsync() => _client.DisposeAsync();
}
