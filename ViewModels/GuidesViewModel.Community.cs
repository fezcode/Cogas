using System.Collections.ObjectModel;
using System.Reactive;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using Cogas.ViewModels.Guides;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>Other people's guides: what the site has for the selected game, fetched into the vault to read.</summary>
public partial class GuidesViewModel
{
    readonly Dictionary<string, List<SiteGuideSummary>> _siteLists = new(StringComparer.Ordinal);

    void InitCommunity()
    {
        GetSiteGuideCommand = ReactiveCommand.CreateFromTask<SiteGuideRow>(GetSiteGuideAsync);
        RefreshSiteGuidesCommand = ReactiveCommand.Create(() =>
        {
            if (SiteGameId is { } id) _siteLists.Remove(id.Value);
            GameChangedForSite();
        });
        RemoveCommunityGuideCommand = ReactiveCommand.Create(RemoveCommunityGuide);
    }

    public ReactiveCommand<SiteGuideRow, Unit> GetSiteGuideCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> RefreshSiteGuidesCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> RemoveCommunityGuideCommand { get; private set; } = null!;

    public ObservableCollection<SiteGuideRow> SiteRows { get; } = new();
    public bool HasSiteRows => SiteRows.Count > 0;

    /// <summary>The last read of the site's list; awaited by tests, ignored by the app.</summary>
    public Task SiteGuidesLoad { get; private set; } = Task.CompletedTask;

    string? _siteGuidesMessage;
    public string? SiteGuidesMessage
    {
        get => _siteGuidesMessage;
        private set
        {
            this.RaiseAndSetIfChanged(ref _siteGuidesMessage, value);
            this.RaisePropertyChanged(nameof(HasSiteGuidesMessage));
            this.RaisePropertyChanged(nameof(ShowSiteSection));
        }
    }

    public bool HasSiteGuidesMessage => !string.IsNullOrEmpty(SiteGuidesMessage);
    public bool ShowSiteSection => HasSiteRows || HasSiteGuidesMessage;

    bool _isGettingSiteGuide;
    public bool IsGettingSiteGuide { get => _isGettingSiteGuide; private set => this.RaiseAndSetIfChanged(ref _isGettingSiteGuide, value); }

    public bool IsCommunityGuide => Guide?.IsCommunity == true;
    public bool CanEditGuide => Guide != null && !Guide.IsCommunity;
    public string CommunityText => Guide is { IsCommunity: true } g
        ? $"By {(g.Author.Name.Length > 0 ? g.Author.Name : "someone else")}, from {SiteHost}. Reviews and corrections are on its page."
        : "";

    /// <summary>The selected game's id on the site, when it has one the site can know.</summary>
    GameId? SiteGameId
    {
        get
        {
            var id = SelectedGame?.Game?.Id ?? (SelectedGame?.Item is { } item ? _services.GameIds.Known(item) : null);
            return id is { IsLocal: false } ? id : null;
        }
    }

    /// <summary>Called when another game is selected: shows what is known and asks the site once per game per run.</summary>
    void GameChangedForSite()
    {
        SiteGuidesMessage = null;
        RefreshSiteRows();
        if (SiteGameId is not { } id || _siteLists.ContainsKey(id.Value)) return;
        SiteGuidesLoad = LoadSiteGuidesAsync(id);
    }

    async Task LoadSiteGuidesAsync(GameId id)
    {
        try
        {
            var all = new List<SiteGuideSummary>();
            string? cursor = null;
            for (var page = 0; page < 4; page++) // 200 guides for one game is more than the list can usefully show
            {
                var list = await _account.Site.GameGuidesAsync(id, cursor);
                foreach (var g in list.Guides)
                    if (all.All(known => known.Id != g.Id)) all.Add(g); // lists are not a snapshot: a guide can repeat across pages
                cursor = list.Next;
                if (cursor == null) break;
            }
            _post(() =>
            {
                _siteLists[id.Value] = all;
                if (SiteGameId?.Value == id.Value) RefreshSiteRows();
            });
        }
        catch (SiteException ex)
        {
            _post(() =>
            {
                if (SiteGameId?.Value != id.Value) return;
                SiteGuidesMessage = ex.Code == "unreachable"
                    ? $"{SiteHost} could not be reached, so other people's guides are not listed."
                    : ex.Message;
            });
        }
    }

    /// <summary>Rebuilds the list from what the site said and what the vault now holds.</summary>
    void RefreshSiteRows()
    {
        SiteRows.Clear();
        if (SiteGameId is { } id && _siteLists.TryGetValue(id.Value, out var list))
        {
            var here = _snapshot.Guides.ToDictionary(g => g.Id);
            foreach (var g in list)
            {
                here.TryGetValue(g.Id, out var local);
                if (local is { IsCommunity: false }) continue; // the author's own guide: it is in the list above
                var action = local == null ? "Get" : (local.Origin?.PublishedRevision ?? 0) < g.Revision ? "Update" : "Open";
                SiteRows.Add(new SiteGuideRow(g, action));
            }
        }
        this.RaisePropertyChanged(nameof(HasSiteRows));
        this.RaisePropertyChanged(nameof(ShowSiteSection));
    }

    /// <summary>Downloads a guide (or its newer revision) into the vault and opens it; one already here is just opened.</summary>
    public async Task GetSiteGuideAsync(SiteGuideRow row)
    {
        if (_vault is not { } vault || SelectedGame is not { } selected || IsGettingSiteGuide || IsPublishing) return;
        if (IsEditing && !FinishEditing()) return;
        var s = row.Guide;
        if (row.Action == "Open")
        {
            Go(new GuideLocation(s.Id));
            return;
        }
        if (SiteGameId is not { } gameId) return;

        IsGettingSiteGuide = true;
        SiteGuidesMessage = null;
        try
        {
            var package = await _account.Site.PackageAsync(s.Id, s.Revision);
            var game = selected.Game ?? vault.EnsureGame(gameId, selected.Title,
                selected.Item != null ? PlayedOnPicker.Listings(selected.Item) : Array.Empty<StoreListing>());
            var origin = new GuideOrigin(_account.Site.AddressText, s.Url, s.Revision, DateTime.UtcNow);
            vault.AddCommunityGuide(game, package, origin, s.Id, asOwn: IsMine(s));

            _siteRevision[s.Id] = s.Revision;
            _lookedUp.Add(s.Id);
            _replacing = true;
            try { Reload(); }
            finally { _replacing = false; }
            SelectedGame = Games.FirstOrDefault(g => g.Game?.Id.Value == gameId.Value) ?? SelectedGame;
            Go(new GuideLocation(s.Id));
        }
        catch (SiteException ex)
        {
            SiteGuidesMessage = ex.Status is 404 or 410 ? "That guide is no longer on the site." : Explain(ex);
        }
        catch (InvalidDataException ex)
        {
            SiteGuidesMessage = "The guide was not added: " + ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SiteGuidesMessage = "The guide could not be stored: " + ex.Message;
        }
        finally
        {
            IsGettingSiteGuide = false;
        }
    }

    /// <summary>Written by the signed-in account: fetched back as the author's own, not as someone else's.</summary>
    bool IsMine(SiteGuideSummary g) =>
        _account.Account is { } me && !string.IsNullOrEmpty(g.AuthorId) && g.AuthorId == me.Id;

    void RemoveCommunityGuide()
    {
        if (Guide is not { IsCommunity: true } guide || _vault is not { } vault || IsPublishing) return;
        try
        {
            vault.DeleteGuide(guide);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "The guide could not be removed: " + ex.Message;
            return;
        }
        CloseGuide();
        Reload();
    }
}
