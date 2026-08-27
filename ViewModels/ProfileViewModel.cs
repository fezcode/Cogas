using System.Reactive;
using Avalonia.Media.Imaging;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One game on a profile list, with the figure that put it there.</summary>
public sealed class ProfileGameRowViewModel
{
    public GameItemViewModel Game { get; }
    public string SubText { get; }

    public ProfileGameRowViewModel(GameItemViewModel game, string subText)
    {
        Game = game;
        SubText = subText;
    }
}

/// <summary>
/// The native profile page behind the sidebar's player card. Everything on it comes
/// from data the app already holds — the player summary the card fetched, and the
/// Steam playtimes the library scan brought in — so opening it costs no requests.
/// </summary>
public sealed class ProfileViewModel : ViewModelBase
{
    readonly LibraryViewModel _library;

    public ReactiveCommand<Unit, Unit> OpenOnSteamCommand { get; }

    public ProfileViewModel(LibraryViewModel library)
    {
        _library = library;
        OpenOnSteamCommand = ReactiveCommand.Create(() =>
        {
            if (_player?.ProfileUrl is { } u) Launcher.OpenUrl(u);
        });
    }

    // ---- who ----

    SteamPlayer? _player;

    Bitmap? _avatar;
    public Bitmap? Avatar { get => _avatar; private set => this.RaiseAndSetIfChanged(ref _avatar, value); }

    public string PlayerName => _player?.PersonaName ?? "Steam profile";
    public bool HasLevel => _player?.Level != null;
    public string LevelText => _player?.Level is { } l ? $"LEVEL {l}" : "";
    public bool HasProfileUrl => _player?.ProfileUrl != null;

    /// <summary>Fed by the sidebar card's own fetch, so the two never disagree.</summary>
    public void SetPlayer(SteamPlayer player, Bitmap? avatar)
    {
        _player = player;
        Avatar = avatar;
        this.RaisePropertyChanged(nameof(PlayerName));
        this.RaisePropertyChanged(nameof(HasLevel));
        this.RaisePropertyChanged(nameof(LevelText));
        this.RaisePropertyChanged(nameof(HasProfileUrl));
    }

    // ---- the numbers ----

    string _gamesText = "0";
    public string GamesText { get => _gamesText; private set => this.RaiseAndSetIfChanged(ref _gamesText, value); }

    string _installedText = "0";
    public string InstalledText { get => _installedText; private set => this.RaiseAndSetIfChanged(ref _installedText, value); }

    string _hoursText = "0 h";
    public string HoursText { get => _hoursText; private set => this.RaiseAndSetIfChanged(ref _hoursText, value); }

    string _unplayedText = "0";
    public string UnplayedText { get => _unplayedText; private set => this.RaiseAndSetIfChanged(ref _unplayedText, value); }

    public List<ProfileGameRowViewModel> MostPlayed { get; private set; } = new();
    public bool HasMostPlayed => MostPlayed.Count > 0;

    public List<ProfileGameRowViewModel> RecentOnSteam { get; private set; } = new();
    public bool HasRecentOnSteam => RecentOnSteam.Count > 0;

    const int ListShown = 8;

    static int SteamMinutes(GameItemViewModel g) => g.Item.Entries
        .Where(e => e.Source == GameSource.Steam)
        .Max(e => (int?)(e.PlaytimeMinutes ?? 0)) ?? 0;

    /// <summary>Recomputed each time the page opens, from the last scan.</summary>
    public void Refresh()
    {
        var steamGames = _library.AllGames
            .Where(g => g.Item.Entries.Any(e => e.Source == GameSource.Steam))
            .ToList();

        GamesText = steamGames.Count.ToString("N0");
        InstalledText = steamGames.Count(g => g.Installed).ToString("N0");

        var totalMinutes = steamGames.Sum(g => (long)SteamMinutes(g));
        HoursText = $"{totalMinutes / 60:N0} h";

        UnplayedText = steamGames
            .Count(g => g.Item.HasStorePlaytime && g.PlaytimeMinutes is <= 0)
            .ToString("N0");

        MostPlayed = steamGames
            .Where(g => SteamMinutes(g) > 0)
            .OrderByDescending(SteamMinutes)
            .Take(ListShown)
            .Select(g => new ProfileGameRowViewModel(g, Playtime.Text(SteamMinutes(g))))
            .ToList();

        RecentOnSteam = steamGames
            .Where(g => g.StoreLastPlayedUtc != null)
            .OrderByDescending(g => g.StoreLastPlayedUtc)
            .Take(ListShown)
            .Select(g => new ProfileGameRowViewModel(g, RelativeTime.Describe(g.StoreLastPlayedUtc)))
            .ToList();

        this.RaisePropertyChanged(nameof(MostPlayed));
        this.RaisePropertyChanged(nameof(HasMostPlayed));
        this.RaisePropertyChanged(nameof(RecentOnSteam));
        this.RaisePropertyChanged(nameof(HasRecentOnSteam));
    }
}
