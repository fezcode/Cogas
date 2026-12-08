using System.Collections.ObjectModel;
using System.Reactive;
using Avalonia;
using Avalonia.Threading;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using Cogas.ViewModels.Guides;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>
/// Editing in place. Changes go to the loaded guide as they are typed and to disk a
/// moment after typing stops, and always before the editor looks at anything else.
/// </summary>
public sealed partial class GuidesViewModel
{
    bool _loadingFields;
    bool _bodyDirty, _metaDirty;
    GuideEntry? _editEntry;
    VaultGuide? _editGuide;
    DispatcherTimer? _saveTimer;

    void InitEditor()
    {
        EditCommand = ReactiveCommand.Create(StartEditing);
        DoneCommand = ReactiveCommand.Create(() => { FinishEditing(); });
        AddEntryCommand = ReactiveCommand.Create(() => AddEntry(asChild: false));
        AddChildCommand = ReactiveCommand.Create(() => AddEntry(asChild: true));
        MoveUpCommand = ReactiveCommand.Create(() => Move(-1));
        MoveDownCommand = ReactiveCommand.Create(() => Move(1));
        IndentCommand = ReactiveCommand.Create(Indent);
        OutdentCommand = ReactiveCommand.Create(Outdent);
        AskDeleteEntryCommand = ReactiveCommand.Create(() => { ConfirmingDeleteEntry = true; });
        ConfirmDeleteEntryCommand = ReactiveCommand.Create(DeleteEntry);
        AskDeleteGuideCommand = ReactiveCommand.Create(() => { ConfirmingDeleteGuide = true; });
        ConfirmDeleteGuideCommand = ReactiveCommand.Create(DeleteGuide);
        CancelDeleteCommand = ReactiveCommand.Create(() => { ConfirmingDeleteEntry = ConfirmingDeleteGuide = false; });
        AddTagCommand = ReactiveCommand.Create(AddTag);
        RemoveTagCommand = ReactiveCommand.Create<string>(RemoveTag);
        RemoveMediaCommand = ReactiveCommand.Create<MediaRow>(RemoveMedia);
    }

    public ReactiveCommand<Unit, Unit> EditCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> DoneCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> AddEntryCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> AddChildCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> MoveUpCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> MoveDownCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> IndentCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> OutdentCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> AskDeleteEntryCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> ConfirmDeleteEntryCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> AskDeleteGuideCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> ConfirmDeleteGuideCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> CancelDeleteCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> AddTagCommand { get; private set; } = null!;
    public ReactiveCommand<string, Unit> RemoveTagCommand { get; private set; } = null!;
    public ReactiveCommand<MediaRow, Unit> RemoveMediaCommand { get; private set; } = null!;

    bool _isEditing;
    public bool IsEditing
    {
        get => _isEditing;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isEditing, value);
            this.RaisePropertyChanged(nameof(IsReading));
            this.RaisePropertyChanged(nameof(HasEditEntry));
            this.RaisePropertyChanged(nameof(ShowEditAside));
            RaiseReaderShape();
        }
    }

    public bool IsReading => HasGuide && !IsEditing;
    public bool HasEditEntry => IsEditing && _editEntry != null;
    public bool ShowEditAside => IsEditing && (UnusedMedia.Count > 0 || BrokenLinks.Count > 0);

    string _saveState = "";
    /// <summary>"Unsaved changes", "Saved", or what went wrong.</summary>
    public string SaveState { get => _saveState; private set => this.RaiseAndSetIfChanged(ref _saveState, value); }

    string? _editorMessage;
    public string? EditorMessage
    {
        get => _editorMessage;
        set
        {
            this.RaiseAndSetIfChanged(ref _editorMessage, value);
            this.RaisePropertyChanged(nameof(HasEditorMessage));
        }
    }

    public bool HasEditorMessage => !string.IsNullOrEmpty(EditorMessage);

    bool _confirmingDeleteEntry, _confirmingDeleteGuide;
    public bool ConfirmingDeleteEntry { get => _confirmingDeleteEntry; private set => this.RaiseAndSetIfChanged(ref _confirmingDeleteEntry, value); }
    public bool ConfirmingDeleteGuide { get => _confirmingDeleteGuide; private set => this.RaiseAndSetIfChanged(ref _confirmingDeleteGuide, value); }

    // ---- the guide's header ----

    string _editTitle = "", _editSummary = "", _editEdition = "", _editGameVersion = "";

    public string EditTitle
    {
        get => _editTitle;
        set
        {
            this.RaiseAndSetIfChanged(ref _editTitle, value);
            if (UserIsEditing) { _editGuide!.Title = value.Trim(); TouchMeta(); RaiseGuideHeader(); }
        }
    }

    public string EditSummary
    {
        get => _editSummary;
        set
        {
            this.RaiseAndSetIfChanged(ref _editSummary, value);
            if (UserIsEditing) { _editGuide!.Summary = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); TouchMeta(); RaiseGuideHeader(); }
        }
    }

    public ObservableCollection<ListingChoice> Listings { get; } = new();

    ListingChoice? _selectedListing;
    /// <summary>Picking a store listing sets store, store id and edition at once.</summary>
    public ListingChoice? SelectedListing
    {
        get => _selectedListing;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedListing, value);
            if (!UserIsEditing || value == null) return;
            _editGuide!.PlayedOn = PlayedOnPicker.For(value.Listing, _editGuide.PlayedOn.GameVersion);
            _loadingFields = true;
            EditEdition = value.Listing.Title ?? "";
            _loadingFields = false;
            TouchMeta();
            RaiseGuideHeader();
        }
    }

    public string EditEdition
    {
        get => _editEdition;
        set
        {
            this.RaiseAndSetIfChanged(ref _editEdition, value);
            if (UserIsEditing) { _editGuide!.PlayedOn = _editGuide.PlayedOn with { Edition = Blank(value) }; TouchMeta(); RaiseGuideHeader(); }
        }
    }

    public string EditGameVersion
    {
        get => _editGameVersion;
        set
        {
            this.RaiseAndSetIfChanged(ref _editGameVersion, value);
            if (UserIsEditing) { _editGuide!.PlayedOn = _editGuide.PlayedOn with { GameVersion = Blank(value) }; TouchMeta(); RaiseGuideHeader(); }
        }
    }

    static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    bool UserIsEditing => IsEditing && !_loadingFields && _editGuide != null;

    // ---- the entry being written ----

    string _entryTitle = "", _entryBody = "", _newTag = "";
    bool _entrySpoiler;

    public string EntryTitle
    {
        get => _entryTitle;
        set
        {
            this.RaiseAndSetIfChanged(ref _entryTitle, value);
            if (!UserIsEditing || _editEntry == null) return;
            _editEntry.Title = value.Trim();
            var row = Outline.FirstOrDefault(r => r.Entry == _editEntry);
            if (row != null) row.Title = _editEntry.Title.Length > 0 ? _editEntry.Title : "Untitled";
            TouchMeta();
        }
    }

    public string EntryBody
    {
        get => _entryBody;
        set
        {
            this.RaiseAndSetIfChanged(ref _entryBody, value ?? "");
            if (!UserIsEditing || _editEntry == null) return;
            _bodyDirty = true;
            Touch();
        }
    }

    public bool EntrySpoiler
    {
        get => _entrySpoiler;
        set
        {
            this.RaiseAndSetIfChanged(ref _entrySpoiler, value);
            if (!UserIsEditing || _editEntry == null) return;
            _editEntry.Spoiler = value;
            TouchMeta();
        }
    }

    public ObservableCollection<string> EntryTags { get; } = new();

    public string NewTag { get => _newTag; set => this.RaiseAndSetIfChanged(ref _newTag, value); }

    void AddTag()
    {
        var tag = NewTag.Trim().Trim(',');
        NewTag = "";
        if (tag.Length == 0 || _editEntry == null || !IsEditing) return;
        if (_editEntry.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) return;
        _editEntry.Tags.Add(tag);
        EntryTags.Add(tag);
        TouchMeta();
    }

    void RemoveTag(string tag)
    {
        if (_editEntry == null || !IsEditing) return;
        _editEntry.Tags.Remove(tag);
        EntryTags.Remove(tag);
        TouchMeta();
    }

    public string EntryFolder => _editGuide?.Folder ?? "";

    // ---- starting, saving, finishing ----

    public void StartEditing()
    {
        if (IsPublishing || IsGettingSiteGuide) return; // what is being sent is what is on disk now; it must not move under the upload
        if (_vault == null || Guide == null || IsEditing || Guide.IsCommunity) return;
        _editGuide = Guide;
        WholeGuide = false;
        EditorMessage = null;
        SaveState = "";
        IsEditing = true;

        _loadingFields = true;
        EditTitle = Guide.Title;
        EditSummary = Guide.Summary ?? "";
        EditEdition = Guide.PlayedOn.Edition ?? "";
        EditGameVersion = Guide.PlayedOn.GameVersion ?? "";

        Listings.Clear();
        var listings = (Guide.Game?.Stores ?? new List<StoreListing>()).ToList();
        if (Guide.Game != null && ItemFor(Guide.Game) is { } item)
            foreach (var l in PlayedOnPicker.Listings(item))
                if (listings.All(k => k.Key != l.Key)) listings.Add(l);
        foreach (var l in listings) Listings.Add(new ListingChoice(l));
        SelectedListing = Listings.FirstOrDefault(l =>
            l.Listing.Store == Guide.PlayedOn.Store && l.Listing.Id == Guide.PlayedOn.StoreId);
        _loadingFields = false;

        if (Current == null) Current = Outline.FirstOrDefault();
        LoadEntryFields();
        RefreshEditorLists();
        this.RaisePropertyChanged(nameof(EntryFolder));
    }

    void LoadEntryFields()
    {
        _loadingFields = true;
        _editEntry = Current?.Entry;
        EntryTitle = _editEntry?.Title ?? "";
        EntryBody = _editEntry != null && _editGuide != null ? _library.Body(_editGuide, _editEntry) : "";
        EntrySpoiler = _editEntry?.Spoiler ?? false;
        EntryTags.Clear();
        if (_editEntry != null)
            foreach (var tag in _editEntry.Tags) EntryTags.Add(tag);
        NewTag = "";
        _loadingFields = false;
        _bodyDirty = false;
        ConfirmingDeleteEntry = ConfirmingDeleteGuide = false;
        this.RaisePropertyChanged(nameof(HasEditEntry));
    }

    /// <summary>Clicking an entry in the outline: read it, or while editing, write it.</summary>
    void SelectEntry(OutlineRow row)
    {
        if (Guide == null) return;
        if (!IsEditing)
        {
            Go(new GuideLocation(Guide.Id, row.Entry.Id));
            return;
        }
        if (!SaveNow()) return; // the words on screen are the only copy: stay with them
        Current = row;
        LoadEntryFields();
    }

    void TouchMeta()
    {
        _metaDirty = true;
        Touch();
    }

    void Touch()
    {
        SaveState = "Unsaved changes";
        if (_scheduleSave != null)
        {
            _scheduleSave(() => SaveNow());
            return;
        }
        // Save a short moment after typing stops.
        _saveTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(900), DispatcherPriority.Background, (_, _) =>
        {
            _saveTimer!.Stop();
            SaveNow();
        });
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>
    /// Writes whatever has changed. Safe to call at any time; does nothing when nothing has.
    /// False when the vault could not be written: the changes are then still only in the
    /// editor, and nothing that would replace them may go ahead.
    /// </summary>
    public bool SaveNow()
    {
        _saveTimer?.Stop();
        if (_vault == null || _editGuide == null || !IsEditing) return true;
        if (!_bodyDirty && !_metaDirty) return true;

        try
        {
            if (_bodyDirty && _editEntry != null)
            {
                // An entry with no text and no file stays a pure heading.
                if (_editEntry.File != null || EntryBody.Trim().Length > 0)
                    _vault.WriteEntry(_editGuide, _editEntry, EntryBody);
                _library.SetBody(_editGuide, _editEntry, EntryBody);
                _backlinks = null;
            }
            _vault.SaveGuide(_editGuide);
            _bodyDirty = _metaDirty = false;
            SaveState = "Saved";
            RefreshEditorLists();
            RaiseGuideHeader();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Piml.PimlException)
        {
            SaveState = "Could not save: " + ex.Message;
            return false;
        }
    }

    /// <summary>Saves and goes back to reading. False, and still editing, when the save did not go through.</summary>
    public bool FinishEditing()
    {
        if (!IsEditing || _editGuide == null || _vault == null) return true;
        var guide = _editGuide;

        // A title left empty would make a nameless row; give it the plain default.
        var renamed = false;
        if (string.IsNullOrWhiteSpace(guide.Title)) { guide.Title = "Untitled guide"; renamed = true; }
        foreach (var e in guide.AllEntries)
            if (string.IsNullOrWhiteSpace(e.Title)) { e.Title = "Untitled"; renamed = true; }
        if (renamed) _metaDirty = true;

        if (!SaveNow())
        {
            EditorMessage = "Your changes are not saved yet, so the editor stays open. " + SaveState;
            return false;
        }
        var keep = _editEntry?.Id ?? CurrentEntryId;
        IsEditing = false;
        _editEntry = null;
        _editGuide = null;
        ConfirmingDeleteEntry = ConfirmingDeleteGuide = false;
        try { _vault.TidyFolder(guide); } catch { }

        RefreshGames();
        RaiseGuideHeader();
        if (_library.Guide(guide.Id) != null) Show(new GuideLocation(guide.Id, keep));
        _stamp = _vault.Stamp(); // our own writes are not news
        return true;
    }

    // ---- structure ----

    static int Height(GuideEntry entry) => 1 + entry.Children.Select(Height).DefaultIfEmpty(0).Max();

    void AfterStructureChange(GuideEntry? select)
    {
        if (_editGuide == null || _vault == null) return;
        string? failure = null;
        try
        {
            _vault.SaveGuide(_editGuide);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Piml.PimlException)
        {
            failure = "Could not save: " + ex.Message;
        }
        BuildOutline();
        Current = Outline.FirstOrDefault(r => r.Entry == select) ?? Outline.FirstOrDefault();
        ExpandTo(Current);
        LoadEntryFields();
        RefreshEditorLists();
        RaiseReaderShape();
        _metaDirty = failure != null; // the new order is still only in memory: the next save writes it
        SaveState = failure ?? "Saved";
    }

    void AddEntry(bool asChild)
    {
        if (!IsEditing || _editGuide == null) return;
        if (!SaveNow()) return;
        EditorMessage = null;
        var guide = _editGuide;
        if (guide.AllEntries.Count() >= _profile.MaxEntries)
        {
            EditorMessage = $"A guide holds at most {_profile.MaxEntries} entries.";
            return;
        }

        var entry = new GuideEntry { Id = guide.NewEntryId(), Title = "New entry" };
        var cur = _editEntry;
        if (asChild && cur != null)
        {
            if (guide.DepthOf(cur) >= _profile.MaxDepth)
            {
                EditorMessage = $"Entries nest at most {_profile.MaxDepth} deep.";
                return;
            }
            cur.Children.Add(entry);
        }
        else if (cur != null)
        {
            var siblings = guide.SiblingsOf(cur);
            siblings.Insert(siblings.IndexOf(cur) + 1, entry);
        }
        else
        {
            guide.Entries.Add(entry);
        }
        AfterStructureChange(entry);
    }

    void Move(int by)
    {
        if (!IsEditing || _editGuide == null || _editEntry is not { } entry) return;
        if (!SaveNow()) return;
        var siblings = _editGuide.SiblingsOf(entry);
        var at = siblings.IndexOf(entry);
        var to = at + by;
        if (to < 0 || to >= siblings.Count) return;
        siblings.RemoveAt(at);
        siblings.Insert(to, entry);
        AfterStructureChange(entry);
    }

    /// <summary>Nests the entry under the one above it.</summary>
    void Indent()
    {
        if (!IsEditing || _editGuide == null || _editEntry is not { } entry) return;
        if (!SaveNow()) return;
        EditorMessage = null;
        var siblings = _editGuide.SiblingsOf(entry);
        var at = siblings.IndexOf(entry);
        if (at <= 0) return;
        if (_editGuide.DepthOf(entry) + Height(entry) > _profile.MaxDepth)
        {
            EditorMessage = $"Entries nest at most {_profile.MaxDepth} deep.";
            return;
        }
        siblings.RemoveAt(at);
        siblings[at - 1].Children.Add(entry);
        AfterStructureChange(entry);
    }

    /// <summary>Lifts the entry out to sit after its parent.</summary>
    void Outdent()
    {
        if (!IsEditing || _editGuide == null || _editEntry is not { } entry) return;
        if (!SaveNow()) return;
        var parent = _editGuide.ParentOf(entry);
        if (parent == null) return;
        var outer = _editGuide.SiblingsOf(parent);
        parent.Children.Remove(entry);
        outer.Insert(outer.IndexOf(parent) + 1, entry);
        AfterStructureChange(entry);
    }

    void DeleteEntry()
    {
        if (!IsEditing || _editGuide == null || _vault == null || _editEntry is not { } entry) return;
        var rows = Outline.ToList();
        var at = rows.FindIndex(r => r.Entry == entry);
        var doomed = entry.SelfAndDescendants().ToHashSet();
        var neighbour = rows.Skip(at + 1).FirstOrDefault(r => !doomed.Contains(r.Entry))?.Entry
                        ?? rows.Take(Math.Max(at, 0)).LastOrDefault(r => !doomed.Contains(r.Entry))?.Entry;
        _bodyDirty = false;
        try
        {
            _vault.DeleteEntry(_editGuide, entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorMessage = "The entry could not be removed: " + ex.Message;
            return;
        }
        _backlinks = null;
        AfterStructureChange(neighbour);
    }

    void DeleteGuide()
    {
        if (_vault == null || Guide is not { } guide) return;
        _saveTimer?.Stop();
        _bodyDirty = _metaDirty = false;
        IsEditing = false;
        _editEntry = null;
        _editGuide = null;
        ConfirmingDeleteGuide = false;
        try
        {
            _vault.DeleteGuide(guide);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "The guide could not be removed: " + ex.Message;
        }
        CloseGuide();
        Reload();
    }

    // ---- pictures, links ----

    public ObservableCollection<MediaRow> UnusedMedia { get; } = new();
    public ObservableCollection<BrokenLinkRow> BrokenLinks { get; } = new();

    public bool HasUnusedMedia => UnusedMedia.Count > 0;
    public bool HasBrokenLinks => BrokenLinks.Count > 0;

    void RefreshEditorLists()
    {
        UnusedMedia.Clear();
        BrokenLinks.Clear();
        if (_editGuide is { } guide)
        {
            var used = guide.AllEntries
                .SelectMany(e => GuideMarkdown.Links(_library.Body(guide, e)))
                .Where(l => l.IsImage)
                .Select(l => Uri.UnescapeDataString(l.Target))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Only pictures Cogas can show are offered for removal; anything else is left alone.
            foreach (var m in guide.Media.Where(m => m.IsImage && !used.Contains(m.File)))
                UnusedMedia.Add(new MediaRow(m, GuideVault.MediaPath(guide, m.File), MarkdownEdit.Image(m.Alt ?? "", m.File)));

            foreach (var b in GuideLinks.Broken(guide, _library))
                BrokenLinks.Add(new BrokenLinkRow(b.Text, b.Target, b.Entry.Title, new GuideLocation(guide.Id, b.Entry.Id)));
        }
        this.RaisePropertyChanged(nameof(HasUnusedMedia));
        this.RaisePropertyChanged(nameof(HasBrokenLinks));
        this.RaisePropertyChanged(nameof(ShowEditAside));
    }

    void RemoveMedia(MediaRow row)
    {
        if (_vault == null || _editGuide == null) return;
        try
        {
            _vault.RemoveMedia(_editGuide, row.Item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorMessage = "The picture could not be removed: " + ex.Message;
        }
        RefreshEditorLists();
    }

    /// <summary>
    /// Processes a pasted, dropped or picked picture into the guide and returns the
    /// Markdown that shows it, for the view to put at the caret. Null when it was refused;
    /// <see cref="EditorMessage"/> then says why.
    /// </summary>
    public async Task<string?> AddImageAsync(byte[] bytes, string source)
    {
        if (!IsEditing || _editGuide is not { } guide || _vault is not { } vault) return null;
        EditorMessage = null;
        if (guide.Media.Count >= _profile.MaxMediaItems)
        {
            EditorMessage = $"A guide holds at most {_profile.MaxMediaItems} pictures.";
            return null;
        }

        var format = _services.Settings.Get(ImageFormatSetting) == "jpeg" ? GuideImageFormat.Jpeg : GuideImageFormat.Webp;
        try
        {
            var image = await Task.Run(() => GuideImages.Process(bytes, _profile, format));
            if (!IsEditing || _editGuide != guide) return null; // the editor moved on while it was encoding
            var item = vault.AddMedia(guide, image, null, source);
            return MarkdownEdit.Image("", item.File);
        }
        catch (ImageRefusedException ex)
        {
            EditorMessage = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorMessage = "The picture could not be stored: " + ex.Message;
        }
        return null;
    }

    /// <summary>Everywhere a link can point, for the link picker: this guide first, then the rest of the vault.</summary>
    public List<LinkChoice> LinkChoices()
    {
        var list = new List<LinkChoice>();
        if (_editGuide is not { } from) return list;

        foreach (var guide in _library.Guides.OrderBy(g => g.Id == from.Id ? 0 : g.Game?.Id == from.Game?.Id ? 1 : 2)
                     .ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase))
        {
            var here = guide.Id == from.Id;
            if (!here) list.Add(new LinkChoice(guide.Title, guide.Game?.Title, GuideLink.To(from, guide, null), new Thickness(0)));
            foreach (var node in GuideOutline.Flatten(GuideOutline.Build(guide, _library)))
            {
                var indent = (here ? 0 : 14) + (node.Depth - 1) * 14;
                list.Add(new LinkChoice(node.Number + "  " + node.Entry.Title, null,
                    GuideLink.To(from, guide, node.Entry), new Thickness(indent, 0, 0, 0)));
                if (!here) continue;
                foreach (var h in node.Headings)
                    list.Add(new LinkChoice(h.Text, "heading", GuideLink.To(from, guide, node.Entry, h.Anchor),
                        new Thickness(indent + 18, 0, 0, 0)));
            }
        }
        return list;
    }
}
