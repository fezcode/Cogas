using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cogas.Models;
using Cogas.Services;

namespace Cogas.Views;

/// <summary>
/// Edits the parameters one game launches with, and — for platforms whose launch URI
/// has nowhere to put parameters — which executable they go to. Closes with the
/// <see cref="LaunchOptions"/> to save, or null when cancelled.
/// </summary>
public partial class LaunchOptionsWindow : Window
{
    readonly GameEntry _entry;
    readonly bool _needsExe;

    /// <summary>Parameterless ctor for the Avalonia designer only.</summary>
    public LaunchOptionsWindow() : this(
        new GameEntry { Source = GameSource.Custom, SourceId = "0", Title = "Game" },
        LaunchOptions.None)
    {
    }

    public LaunchOptionsWindow(GameEntry entry, LaunchOptions current)
    {
        InitializeComponent();
        Cogas.Services.ChromeHost.Attach(this);
        Cogas.Services.WindowMaterial.AttachDialog(this);
        _entry = entry;
        _needsExe = LaunchPlan.ArgsNeedExecutable(entry);

        HeaderTitle.Text = entry.Title;
        HeaderSubtitle.Text = $"{entry.Source.DisplayName()} · {entry.InstallDir ?? "no install folder detected"}";

        ArgsBox.Text = current.Args ?? "";
        ExeHint.Text = _needsExe
            ? $"{entry.Source.DisplayName()} starts this game through a link that carries no parameters. " +
              "To pass any, Cogas has to run the game's executable itself — pick it here."
            : $"Optional. Leave this empty and {entry.Source.DisplayName()} keeps launching the game as it does now.";

        FillCandidates(current.ExePath);

        ArgsBox.TextChanged += (_, _) => UpdateRoute();
        ExeBox.SelectionChanged += (_, _) => UpdateRoute();
        UpdateRoute();
    }

    /// <summary>
    /// The install folder's executables, best guess first, plus a blank entry meaning
    /// "leave it to the platform". A path the user typed or browsed to earlier is kept
    /// even when it is not in the folder any more, so saving does not silently drop it.
    /// </summary>
    void FillCandidates(string? selected)
    {
        var items = new List<string> { UsePlatform };
        items.AddRange(GameExecutables.Find(_entry.InstallDir, _entry.Title));
        if (selected != null && !items.Contains(selected, StringComparer.OrdinalIgnoreCase))
            items.Insert(1, selected);

        ExeBox.ItemsSource = items;
        ExeBox.SelectedItem = selected ?? UsePlatform;
    }

    /// <summary>The "no override" row, so the dropdown says what blank means.</summary>
    const string UsePlatform = "— use the platform launcher —";

    string? ChosenExe
    {
        get
        {
            var chosen = ExeBox.SelectedItem as string;
            return chosen == null || chosen == UsePlatform ? null : chosen;
        }
    }

    LaunchOptions Current => new LaunchOptions(ChosenExe, ArgsBox.Text).Trimmed();

    void UpdateRoute()
    {
        var options = Current;
        var plan = LaunchPlan.Resolve(_entry, options);

        RouteText.Text = plan == null
            ? "Nothing to launch — choose an executable."
            : plan.Kind switch
            {
                LaunchKind.Executable => plan.Target + (plan.Args is { } a ? " " + a : ""),
                _ => plan.Target,
            };

        // Only warn when the platform's own launcher is actually being stepped around.
        var bypassing = options.ExePath != null && _entry.LaunchUri?.Contains("://") == true;
        WarnBorder.IsVisible = bypassing;
        if (bypassing)
            WarnText.Text =
                $"Cogas will start the game without going through {_entry.Source.DisplayName()}. " +
                "Some games need their launcher running for the overlay, cloud saves or online play, " +
                "and a few refuse to start at all. Reset to defaults if this one does.";

        ErrorBorder.IsVisible = false;
    }

    async void OnBrowseExe(object? sender, RoutedEventArgs e)
    {
        var start = _entry.InstallDir;
        var options = new FilePickerOpenOptions
        {
            Title = $"Choose the executable for {_entry.Title}",
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Programs") { Patterns = new[] { "*.exe", "*.bat", "*.cmd" } },
                FilePickerFileTypes.All,
            },
        };
        if (!string.IsNullOrWhiteSpace(start) && Directory.Exists(start))
        {
            try { options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start); }
            catch { /* a folder we cannot hand the picker is not worth failing over */ }
        }

        var files = await StorageProvider.OpenFilePickerAsync(options);
        if (files.Count == 0) return;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        FillCandidates(path);
        UpdateRoute();
    }

    void OnReset(object? sender, RoutedEventArgs e) => Close(LaunchOptions.None);

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    void OnSave(object? sender, RoutedEventArgs e)
    {
        var options = Current;

        if (options.ExePath is { } exe && !File.Exists(exe))
        {
            ShowError("That executable no longer exists. Pick one that does, or clear the field.");
            return;
        }

        // Saving parameters that the platform would throw away looks like it worked
        // and never does, so say so while it can still be fixed.
        if (options.Args != null && options.ExePath == null && _needsExe)
        {
            ShowError($"{_entry.Source.DisplayName()} cannot pass parameters through its own launcher. " +
                      "Choose the game's executable so Cogas can pass them itself.");
            return;
        }

        Close(options);
    }

    void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBorder.IsVisible = true;
    }
}
