using System.Collections.ObjectModel;
using System.Reactive;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One row in the Steam search results — everything shown comes from the
/// search response itself, so a list costs one request rather than one per row.</summary>
public sealed class SteamSearchRowViewModel : ViewModelBase
{
    public string AppId { get; }
    public string Name { get; }
    public string PriceText { get; }
    public string DiscountText { get; }
    public bool IsDiscounted => DiscountText.Length > 0;
    public string MetascoreText { get; }
    public bool HasMetascore => MetascoreText.Length > 0;

    readonly string? _thumbnailUrl;

    Bitmap? _thumbnail;
    public Bitmap? Thumbnail { get => _thumbnail; private set => this.RaiseAndSetIfChanged(ref _thumbnail, value); }

    /// <summary>Which front-page shelf the row came from; empty for search results.</summary>
    public string TagText { get; }
    public bool HasTag => TagText.Length > 0;

    SteamOwnership _ownership;
    /// <summary>Stamped from the library when the row is made, so search results say
    /// at a glance which games are already yours.</summary>
    public SteamOwnership Ownership
    {
        get => _ownership;
        set
        {
            this.RaiseAndSetIfChanged(ref _ownership, value);
            this.RaisePropertyChanged(nameof(OwnershipText));
            this.RaisePropertyChanged(nameof(HasOwnershipBadge));
        }
    }

    public bool HasOwnershipBadge => Ownership != SteamOwnership.NotOwned;

    public string OwnershipText => Ownership switch
    {
        SteamOwnership.Installed => "INSTALLED",
        SteamOwnership.Owned => "IN LIBRARY",
        _ => "",
    };

    /// <param name="priceText">Overrides the formatted price — the tag browser gets
    /// Steam's own display string, which carries no machine-readable currency.</param>
    public SteamSearchRowViewModel(SteamSearchResult r, string tag = "", string? priceText = null)
    {
        AppId = r.AppId;
        Name = r.Name;
        TagText = tag;
        _thumbnailUrl = r.Thumbnail;
        PriceText = priceText ?? Money.Format(r.Price, r.Currency, freeWhenNull: false);
        DiscountText = r.DiscountPercent > 0 ? $"-{r.DiscountPercent}%" : "";
        MetascoreText = r.Metascore is { } m ? m.ToString() : "";
    }

    public async Task LoadThumbnailAsync(CoverCache covers)
    {
        if (_thumbnail != null || _thumbnailUrl == null) return;
        var bmp = await covers.GetAsync(_thumbnailUrl).ConfigureAwait(false);
        if (bmp != null) await Dispatcher.UIThread.InvokeAsync(() => Thumbnail = bmp);
    }
}

/// <summary>One clickable tag chip on the store page pane.</summary>
public sealed class TagChipViewModel
{
    public string Name { get; }
    public ReactiveCommand<Unit, Unit> SearchCommand { get; }

    public TagChipViewModel(string name, Func<string, Task> search)
    {
        Name = name;
        SearchCommand = ReactiveCommand.CreateFromTask(() => search(name));
    }
}

/// <summary>One screenshot on the store page.</summary>
public sealed class ScreenshotViewModel : ViewModelBase
{
    readonly string _url;

    Bitmap? _image;
    public Bitmap? Image { get => _image; private set => this.RaiseAndSetIfChanged(ref _image, value); }

    public ScreenshotViewModel(SteamScreenshot s) => _url = s.Thumbnail;

    public async Task LoadAsync(CoverCache covers)
    {
        var bmp = await covers.GetAsync(_url).ConfigureAwait(false);
        if (bmp != null) await Dispatcher.UIThread.InvokeAsync(() => Image = bmp);
    }
}

/// <summary>
/// The Steam tab of the Store page: search the storefront, and render the selected
/// game's page natively rather than embedding a browser.
///
/// Needs no API key — these are the storefront endpoints, not the Web API — so this
/// tab works on a fresh install where the Deals tab is still asking for one.
/// </summary>
public sealed class SteamStoreViewModel : ViewModelBase
{
    readonly AppServices _services;
    readonly Func<string, SteamOwnership> _ownership;

    public SteamStoreViewModel(AppServices services, Func<string, SteamOwnership> ownership)
    {
        _services = services;
        _ownership = ownership;
        SearchCommand = ReactiveCommand.CreateFromTask(SearchAsync);
        AcceptTagSuggestionCommand = ReactiveCommand.Create<string>(AcceptTagSuggestion);
        RemoveTagCommand = ReactiveCommand.Create<string>(RemoveTag);
        PlayCommand = ReactiveCommand.Create(() =>
        {
            if (Selected != null) Launcher.OpenUrl($"steam://rungameid/{Selected.AppId}");
        });
        InstallCommand = ReactiveCommand.Create(() =>
        {
            // Cogas only asks; Steam owns the dialog, the disk choice, the download.
            if (Selected != null) Launcher.OpenUrl($"steam://install/{Selected.AppId}");
        });
        OpenOnSteamCommand = ReactiveCommand.Create(() =>
        {
            if (Selected != null) Launcher.OpenUrl($"steam://store/{Selected.AppId}");
        });
        OpenInBrowserCommand = ReactiveCommand.Create(() =>
        {
            if (Selected != null)
                Launcher.OpenUrl($"https://store.steampowered.com/app/{Selected.AppId}/");
        });

        this.WhenAnyValue(x => x.Selected).Subscribe(row =>
        {
            if (row != null) _ = LoadPageAsync(row);
        });
    }

    string _query = "";
    public string Query
    {
        get => _query;
        set
        {
            this.RaiseAndSetIfChanged(ref _query, value);
            UpdateTagSuggestions();
        }
    }

    string _status = "Search Steam to see any game's store page here.";
    public string Status { get => _status; private set => this.RaiseAndSetIfChanged(ref _status, value); }

    bool _busy;
    public bool Busy { get => _busy; private set => this.RaiseAndSetIfChanged(ref _busy, value); }

    bool _hasSearched;
    /// <summary>False until the first search: the pane shows an invitation, not an
    /// empty results column and a floating status line.</summary>
    public bool HasSearched
    {
        get => _hasSearched;
        private set
        {
            this.RaiseAndSetIfChanged(ref _hasSearched, value);
            this.RaisePropertyChanged(nameof(ShowPaneStatus));
        }
    }

    /// <summary>The between-states message: searched, but no page on screen yet.</summary>
    public bool ShowPaneStatus => HasSearched && !HasPage;

    public ObservableCollection<SteamSearchRowViewModel> Results { get; } = new();

    SteamSearchRowViewModel? _selected;
    public SteamSearchRowViewModel? Selected { get => _selected; set => this.RaiseAndSetIfChanged(ref _selected, value); }

    public ObservableCollection<ScreenshotViewModel> Screenshots { get; } = new();

    /// <summary>The open page's user tags, strongest first; each chip browses the tag.</summary>
    public ObservableCollection<TagChipViewModel> PageTags { get; } = new();

    bool _hasPageTags;
    public bool HasPageTags { get => _hasPageTags; private set => this.RaiseAndSetIfChanged(ref _hasPageTags, value); }

    public ReactiveCommand<Unit, Unit> SearchCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenOnSteamCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenInBrowserCommand { get; }
    public ReactiveCommand<Unit, Unit> PlayCommand { get; }
    public ReactiveCommand<Unit, Unit> InstallCommand { get; }

    /// <summary>All result rows go through here so each carries its library standing.</summary>
    SteamSearchRowViewModel Row(SteamSearchResult r, string tag = "", string? priceText = null) =>
        new(r, tag, priceText) { Ownership = _ownership(r.AppId) };

    // ---- the open page's standing in the library ----

    SteamOwnership _pageOwnership;
    public SteamOwnership PageOwnership
    {
        get => _pageOwnership;
        private set
        {
            this.RaiseAndSetIfChanged(ref _pageOwnership, value);
            this.RaisePropertyChanged(nameof(IsPageInstalled));
            this.RaisePropertyChanged(nameof(IsPageOwned));
        }
    }

    public bool IsPageInstalled => PageOwnership == SteamOwnership.Installed;
    public bool IsPageOwned => PageOwnership == SteamOwnership.Owned;

    // ---- the front page ----
    //
    // Steam's own shelves fill the pane before the first search, so opening the tab
    // shows something to browse rather than an empty column. A search replaces them;
    // they come back the next time the tab opens with the search cleared.

    // ---- browsing by tag ----
    //
    // One box speaks both languages: plain words search titles, "tag:" tokens narrow
    // by tag, and both together browse the catalogue — see StoreQuery for the grammar.

    List<string> _tagNames = new();
    /// <summary>Popular tag names, backing the tag: completions and the grammar.</summary>
    public List<string> TagNames { get => _tagNames; private set => this.RaiseAndSetIfChanged(ref _tagNames, value); }

    /// <summary>Completions for the tag: token being typed.</summary>
    public ObservableCollection<string> TagSuggestions { get; } = new();

    bool _showTagSuggestions;
    public bool ShowTagSuggestions
    {
        get => _showTagSuggestions;
        private set => this.RaiseAndSetIfChanged(ref _showTagSuggestions, value);
    }

    public ReactiveCommand<string, Unit> AcceptTagSuggestionCommand { get; }

    async Task LoadTagNamesAsync()
    {
        if (TagNames.Count > 0) return;
        var tags = await _services.SteamStore.TagsAsync();
        if (tags.Count > 0)
            TagNames = tags.Select(t => t.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    void UpdateTagSuggestions()
    {
        var text = Query;
        var idx = text.LastIndexOf("tag:", StringComparison.OrdinalIgnoreCase);
        if (idx < 0 || TagNames.Count == 0)
        {
            ShowTagSuggestions = false;
            return;
        }

        var fragment = text[(idx + 4)..].Trim();
        var matches = (fragment.Length == 0
                ? TagNames
                : TagNames.Where(n => n.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .Take(8)
            .ToList();

        // The fragment already IS the tag — nothing left to complete.
        if (matches.Count == 1 && string.Equals(matches[0], fragment, StringComparison.OrdinalIgnoreCase))
            matches.Clear();

        TagSuggestions.Clear();
        foreach (var m in matches) TagSuggestions.Add(m);
        ShowTagSuggestions = TagSuggestions.Count > 0;
    }

    // ---- tag pills ----
    //
    // Tags live as pills inside the search bar, not as text: a completed or searched
    // tag: token turns into a chip beside the input, with an × to take it off and
    // backspace-on-empty eating the most recent one.

    /// <summary>The active tag filters, shown as pills in the search bar.</summary>
    public ObservableCollection<string> ActiveTags { get; } = new();

    public ReactiveCommand<string, Unit> RemoveTagCommand { get; }

    void RemoveTag(string name)
    {
        if (!ActiveTags.Remove(name)) return;
        ReSearchAfterPillChange();
    }

    /// <summary>Backspace in an empty input eats the most recent pill.</summary>
    public void RemoveLastTag()
    {
        if (ActiveTags.Count == 0) return;
        ActiveTags.RemoveAt(ActiveTags.Count - 1);
        ReSearchAfterPillChange();
    }

    void ReSearchAfterPillChange()
    {
        // Removing a filter refreshes a search already on screen; with nothing left
        // to search for, the results simply stay until the user asks again.
        if (HasSearched && (ActiveTags.Count > 0 || Query.Trim().Length > 0))
            _ = SearchAsync();
    }

    /// <summary>Adds a pill for the tag name, resolved against Steam's list.</summary>
    bool TryAddTagPill(string wanted)
    {
        var match = TagNames.FirstOrDefault(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase))
                    ?? TagNames.FirstOrDefault(n => n.Contains(wanted, StringComparison.OrdinalIgnoreCase));
        if (match == null)
        {
            Status = $"Steam has no browseable tag called '{wanted}'.";
            return false;
        }
        if (!ActiveTags.Contains(match)) ActiveTags.Add(match);
        return true;
    }

    /// <summary>Turns the tag: token being typed into a pill.</summary>
    public void AcceptTagSuggestion(string name)
    {
        var text = Query;
        var idx = text.LastIndexOf("tag:", StringComparison.OrdinalIgnoreCase);
        Query = idx < 0 ? text : text[..idx].TrimEnd();
        if (!ActiveTags.Contains(name)) ActiveTags.Add(name);
        ShowTagSuggestions = false;
    }

    /// <summary>Browse one tag — from a chip on a page or the library drawer. The tag
    /// arrives as a pill in the search bar, replacing whatever was there.</summary>
    public Task SearchByTagNameAsync(string name)
    {
        ActiveTags.Clear();
        ActiveTags.Add(name);
        Query = "";
        ShowTagSuggestions = false;
        return SearchAsync();
    }

    /// <summary>The tag:-token half of a search: resolve names, browse the catalogue.</summary>
    async Task BrowseCatalogAsync(StoreQuery query)
    {
        var tags = await _services.SteamStore.TagsAsync();
        var ids = new List<int>();
        var names = new List<string>();
        foreach (var wanted in query.Tags)
        {
            // Exact name first; otherwise the first tag containing what was typed,
            // so "rogue" finds Roguelike without Steam's exact capitalisation.
            var tag = tags.FirstOrDefault(t => string.Equals(t.Name, wanted, StringComparison.OrdinalIgnoreCase))
                      ?? tags.FirstOrDefault(t => t.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            if (tag == null)
            {
                Status = $"Steam has no browseable tag called '{wanted}'.";
                return;
            }
            if (!ids.Contains(tag.Id))
            {
                ids.Add(tag.Id);
                names.Add(tag.Name);
            }
        }

        HasSearched = true;
        Busy = true;
        var what = (query.Term.Length > 0 ? $"'{query.Term}' " : "") +
                   $"tagged {string.Join(" + ", names)}";
        Status = $"Browsing {what}...";
        try
        {
            var (rows, total) = await _services.SteamStore.BrowseAsync(query.Term, ids);

            Results.Clear();
            Selected = null;
            ClearPage();
            foreach (var row in rows)
                Results.Add(Row(
                    new SteamSearchResult(row.AppId, row.Name, row.Thumbnail, null, null, row.DiscountPercent, null),
                    priceText: row.PriceText));

            Status = rows.Count == 0
                ? $"Nothing on Steam {what}."
                : total > rows.Count
                    ? $"{total:N0} games {what} — showing the top {rows.Count}."
                    : $"{rows.Count} games {what}.";

            foreach (var row in Results.ToList())
                _ = row.LoadThumbnailAsync(_services.Covers);
        }
        catch (Exception ex)
        {
            Status = "Browsing Steam failed: " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    public async Task EnsureFeaturedAsync()
    {
        // The tag box's autocomplete is independent of the shelves and cheap.
        _ = LoadTagNamesAsync();

        // Never stomp a search the user has running, and don't re-fetch what is
        // already on screen — FeaturedAsync caches for an hour anyway.
        if (HasSearched || Busy) return;

        Busy = true;
        Status = "Loading Steam's front page...";
        try
        {
            var featured = await _services.SteamStore.FeaturedAsync();
            if (!featured.Any || HasSearched)
            {
                if (!HasSearched) Status = "Search Steam to see any game's store page here.";
                return;
            }

            Results.Clear();
            Selected = null;
            ClearPage();

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (shelf, tag) in new[]
                     {
                         (featured.TopSellers, "TOP SELLER"),
                         (featured.Specials, "SPECIAL"),
                         (featured.NewReleases, "NEW"),
                     })
                foreach (var item in shelf)
                {
                    if (!seen.Add(item.AppId)) continue;
                    Results.Add(Row(new SteamSearchResult(
                        item.AppId, item.Name, item.Capsule,
                        item.Price, item.Currency, item.DiscountPercent, null), tag));
                }

            HasSearched = true;
            Status = "Featured on Steam right now — pick one, or search for anything else.";

            foreach (var row in Results.ToList())
                _ = row.LoadThumbnailAsync(_services.Covers);
        }
        catch (Exception ex)
        {
            Status = "Could not load Steam's front page: " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>
    /// Jumps straight to one app's page — how the Deals and Wishlist tabs land here.
    /// The row joins the top of whatever list is showing so the selection has a home.
    /// </summary>
    public void ShowApp(string appId, string name)
    {
        HasSearched = true;
        var row = Results.FirstOrDefault(r => r.AppId == appId);
        if (row == null)
        {
            row = Row(new SteamSearchResult(appId, name, null, null, null, 0, null));
            Results.Insert(0, row);
            _ = row.LoadThumbnailAsync(_services.Covers);
        }
        Selected = row;
    }

    async Task SearchAsync()
    {
        if (Busy) return;
        ShowTagSuggestions = false;

        // The grammar needs the tag list to tell a multi-word tag from title words;
        // cached after the first fetch, so this is normally instant.
        await LoadTagNamesAsync();

        // Any tag: tokens still sitting in the text become pills before the search
        // runs, so typed and clicked tags end up in the same place.
        var parsed = StoreQuery.Parse(Query.Trim(),
            fragment => TagNames.Any(n => n.Contains(fragment, StringComparison.OrdinalIgnoreCase)));
        foreach (var wanted in parsed.Tags)
            if (!TryAddTagPill(wanted))
                return;
        if (parsed.Tags.Count > 0) Query = parsed.Term;

        var term = parsed.Term;
        if (ActiveTags.Count > 0)
        {
            await BrowseCatalogAsync(new StoreQuery(term, ActiveTags.ToList()));
            return;
        }
        if (term.Length == 0) return;

        HasSearched = true;
        Busy = true;
        Status = $"Searching Steam for '{term}'...";
        try
        {
            var found = await _services.SteamStore.SearchAsync(term);

            Results.Clear();
            Selected = null;
            ClearPage();
            foreach (var r in found) Results.Add(Row(r));

            Status = found.Count == 0
                ? $"Nothing on Steam for '{term}'."
                : $"{found.Count} on Steam — pick one to see its page.";

            foreach (var row in Results.ToList())
                _ = row.LoadThumbnailAsync(_services.Covers);
        }
        catch (Exception ex)
        {
            Status = "Steam search failed: " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    // ---- the page itself ----

    bool _hasPage;
    public bool HasPage
    {
        get => _hasPage;
        private set
        {
            this.RaiseAndSetIfChanged(ref _hasPage, value);
            this.RaisePropertyChanged(nameof(ShowPaneStatus));
        }
    }

    string _title = "";
    public string Title { get => _title; private set => this.RaiseAndSetIfChanged(ref _title, value); }

    Bitmap? _header;
    public Bitmap? Header { get => _header; private set => this.RaiseAndSetIfChanged(ref _header, value); }

    string _description = "";
    public string Description { get => _description; private set => this.RaiseAndSetIfChanged(ref _description, value); }

    string _priceText = "";
    public string PriceText { get => _priceText; private set => this.RaiseAndSetIfChanged(ref _priceText, value); }

    string _discountText = "";
    public string DiscountText
    {
        get => _discountText;
        private set
        {
            this.RaiseAndSetIfChanged(ref _discountText, value);
            this.RaisePropertyChanged(nameof(IsDiscounted));
        }
    }

    public bool IsDiscounted => DiscountText.Length > 0;

    string _developerText = "";
    public string DeveloperText { get => _developerText; private set => this.RaiseAndSetIfChanged(ref _developerText, value); }

    string _releaseText = "";
    public string ReleaseText { get => _releaseText; private set => this.RaiseAndSetIfChanged(ref _releaseText, value); }

    string _genresText = "";
    public string GenresText { get => _genresText; private set => this.RaiseAndSetIfChanged(ref _genresText, value); }

    string _categoriesText = "";
    public string CategoriesText { get => _categoriesText; private set => this.RaiseAndSetIfChanged(ref _categoriesText, value); }

    string _reviewsText = "";
    public string ReviewsText
    {
        get => _reviewsText;
        private set
        {
            this.RaiseAndSetIfChanged(ref _reviewsText, value);
            this.RaisePropertyChanged(nameof(HasReviews));
        }
    }

    public bool HasReviews => ReviewsText.Length > 0;

    string _requirementsText = "";
    public string RequirementsText
    {
        get => _requirementsText;
        private set
        {
            this.RaiseAndSetIfChanged(ref _requirementsText, value);
            this.RaisePropertyChanged(nameof(HasRequirements));
        }
    }

    public bool HasRequirements => RequirementsText.Length > 0;

    async Task LoadPageAsync(SteamSearchRowViewModel row)
    {
        // Show what the search row already told us straight away; the rest fills in.
        Title = row.Name;
        Status = $"Loading {row.Name}...";
        ClearPage();

        var page = await _services.SteamStore.PageAsync(row.AppId);
        if (page == null || page == SteamAppDetails.Empty)
        {
            Status = $"Steam did not return a page for {row.Name}.";
            return;
        }

        // The selection can move while a page is in flight; a late arrival must not
        // overwrite the page the user is now looking at.
        if (!ReferenceEquals(Selected, row)) return;

        Title = page.Name ?? row.Name;
        Description = page.ShortDescription;
        PriceText = Money.Format(page.Price, page.Currency, page.IsFree);
        DiscountText = page.DiscountPercent > 0 ? $"-{page.DiscountPercent}%" : "";
        DeveloperText = Join(page.Developers, page.Publishers);
        ReleaseText = page.ReleaseDate ?? "";
        GenresText = string.Join(" · ", page.Genres);
        CategoriesText = string.Join(" · ", page.Categories.Take(8));
        ReviewsText = page.RecommendationCount is { } n ? $"{n:N0} reviews" : "";
        RequirementsText = page.RequirementsMinimum;
        PageOwnership = row.Ownership;
        HasPage = true;
        Status = Title;

        _ = LoadPageTagsAsync(row);

        if (page.HeaderImage != null)
        {
            var bmp = await _services.Covers.GetAsync(page.HeaderImage).ConfigureAwait(false);
            if (bmp != null && ReferenceEquals(Selected, row))
                await Dispatcher.UIThread.InvokeAsync(() => Header = bmp);
        }

        foreach (var shot in page.Screenshots.Take(6))
        {
            if (!ReferenceEquals(Selected, row)) return;
            var vm = new ScreenshotViewModel(shot);
            Screenshots.Add(vm);
            _ = vm.LoadAsync(_services.Covers);
        }
    }

    async Task LoadPageTagsAsync(SteamSearchRowViewModel row)
    {
        try
        {
            var names = await _services.SteamStore.AppTagNamesAsync(row.AppId);
            if (!ReferenceEquals(Selected, row)) return;
            PageTags.Clear();
            foreach (var name in names)
                PageTags.Add(new TagChipViewModel(name, SearchByTagNameAsync));
            HasPageTags = PageTags.Count > 0;
        }
        catch
        {
            // Tags are trim on the page; a failed fetch just leaves them off.
        }
    }

    void ClearPage()
    {
        HasPage = false;
        PageOwnership = SteamOwnership.NotOwned;
        Header = null;
        Description = PriceText = DiscountText = DeveloperText = "";
        ReleaseText = GenresText = CategoriesText = ReviewsText = RequirementsText = "";
        Screenshots.Clear();
        PageTags.Clear();
        HasPageTags = false;
    }

    /// <summary>"Valve" when they match, "Studio · Publisher" when they do not.</summary>
    static string Join(IReadOnlyList<string> developers, IReadOnlyList<string> publishers)
    {
        var dev = string.Join(", ", developers);
        var pub = string.Join(", ", publishers);
        if (dev.Length == 0) return pub;
        if (pub.Length == 0 || string.Equals(dev, pub, StringComparison.OrdinalIgnoreCase)) return dev;
        return $"{dev} · {pub}";
    }
}
