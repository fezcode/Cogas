using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using Cogas.ViewModels;
using Cogas.ViewModels.Guides;
using Cogas.Views.Guides;

namespace Cogas.Views;

public partial class GuidesView : UserControl
{
    GuidesViewModel? _vm;
    Window? _window;
    List<LinkChoice> _linkChoices = new();
    readonly DispatcherTimer _runningPoll = new() { Interval = TimeSpan.FromSeconds(15) };

    public GuidesView()
    {
        InitializeComponent();
        _runningPoll.Tick += (_, _) => _vm?.PollRunning();

        AddHandler(KeyDownEvent, OnViewKeyDown, RoutingStrategies.Tunnel);
        BodyBox.AddHandler(KeyDownEvent, OnBodyKeyDown, RoutingStrategies.Tunnel);
        BodyBox.AddHandler(DragDrop.DragOverEvent, OnBodyDragOver);
        BodyBox.AddHandler(DragDrop.DropEvent, OnBodyDrop);
    }

    GuidesViewModel? Vm => DataContext as GuidesViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null)
        {
            _vm.ScrollRequested -= OnScrollRequested;
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }
        _vm = Vm;
        if (_vm != null)
        {
            _vm.ScrollRequested += OnScrollRequested;
            _vm.PropertyChanged += OnVmPropertyChanged;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null)
        {
            _window.Activated += OnWindowActivated;
            _window.Closing += OnWindowClosing;
        }
        _runningPoll.Start();
        _vm?.PollRunning();
        _vm?.ReloadIfChanged(); // guides edited outside Cogas show up when the tab is opened
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window != null)
        {
            _window.Activated -= OnWindowActivated;
            _window.Closing -= OnWindowClosing;
        }
        _window = null;
        _runningPoll.Stop();
        _vm?.SaveNow(); // leaving the tab mid-sentence loses nothing
    }

    void OnWindowActivated(object? sender, EventArgs e) => _vm?.ReloadIfChanged();

    // Closing the app within a moment of the last keystroke must not lose that keystroke.
    void OnWindowClosing(object? sender, WindowClosingEventArgs e) => _vm?.SaveNow();

    void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GuidesViewModel.LightboxPath)) ShowLightbox();
        else if (e.PropertyName == nameof(GuidesViewModel.IsEditing) && _vm is { IsEditing: true } vm)
        {
            // A guide that has no name yet opens on its details; one being added to opens on the writing.
            DetailsToggle.IsChecked = vm.EditTitle == "Untitled guide";
            PreviewToggle.IsChecked = Bounds.Width >= 1000;
            OnPreviewToggled(null, new RoutedEventArgs());
        }
    }

    void OnPreviewToggled(object? sender, RoutedEventArgs e)
    {
        if (BodyGrid == null || PreviewPane == null) return;
        var shown = PreviewToggle.IsChecked == true;
        PreviewPane.IsVisible = shown;
        BodyGrid.ColumnDefinitions = new ColumnDefinitions(shown ? "*,14,*" : "*,0,0");
    }

    // =====================================================================
    // Setup
    // =====================================================================

    async Task<string?> PickFolderAsync(string title)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });
        return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
    }

    async void OnCreateVault(object? sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync("Where should the CogasGuidesVault folder go?");
        if (folder != null) Vm?.CreateVaultIn(folder);
    }

    async void OnUseVault(object? sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync("Choose your guides vault");
        if (folder != null) Vm?.UseVault(folder);
    }

    void OnLookAgain(object? sender, RoutedEventArgs e) => Vm?.LookAgain();

    void OnDismissNotice(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) vm.Notice = null;
    }

    void OnDismissEditorMessage(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) vm.EditorMessage = null;
    }

    // =====================================================================
    // Keys
    // =====================================================================

    void OnViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { IsReady: true } vm) return;

        if (e.Key == Key.Escape)
        {
            if (vm.HasLightbox) vm.CloseLightboxCommand.Execute().Subscribe();
            else if (vm.IsSearching) vm.Query = "";
            else return;
            e.Handled = true;
        }
        else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Left or Key.Right && vm.IsReading)
        {
            (e.Key == Key.Left ? vm.BackCommand : vm.ForwardCommand).Execute().Subscribe();
            e.Handled = true;
        }
    }

    // =====================================================================
    // The reader: scrolling and the large picture
    // =====================================================================

    void OnScrollRequested(string? anchor) =>
        Dispatcher.UIThread.Post(() => ScrollTo(anchor), DispatcherPriority.Background);

    void ScrollTo(string? anchor)
    {
        if (_vm is not { } vm) return;
        var currentId = vm.Current?.Entry.Id;
        var views = SectionList.GetVisualDescendants().OfType<MarkdownView>().ToList();

        Control? target = null;
        if (anchor != null)
        {
            // The same heading text can appear in several entries: the current one wins.
            target = views.FirstOrDefault(v => Equals(v.Tag, currentId))?.FindAnchor(anchor)
                     ?? views.Select(v => v.FindAnchor(anchor)).FirstOrDefault(c => c != null);
        }
        if (target == null && vm.WholeGuide && currentId != null)
            target = views.FirstOrDefault(v => Equals(v.Tag, currentId))?.GetVisualParent()?.GetVisualParent() as Control;

        if (target == null || ReaderScroll.Content is not Visual content ||
            target.TranslatePoint(default, content) is not { } point)
        {
            ReaderScroll.Offset = default;
            return;
        }
        ReaderScroll.Offset = new Vector(0, Math.Max(0, point.Y - 18));
    }

    void ShowLightbox()
    {
        var old = LightboxImage.Source as Bitmap;
        LightboxImage.Source = null;
        old?.Dispose();
        if (_vm?.LightboxPath is not { } path || !File.Exists(path)) return;
        try
        {
            using var stream = File.OpenRead(path);
            LightboxImage.Source = new Bitmap(stream);
        }
        catch (Exception)
        {
            _vm.CloseLightboxCommand.Execute().Subscribe(); // a picture that will not open is not worth a dark screen
        }
    }

    void OnLightboxPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is { } vm) vm.CloseLightboxCommand.Execute().Subscribe();
        e.Handled = true;
    }

    // =====================================================================
    // The editor: the toolbar works on the text box's selection
    // =====================================================================

    void Apply(Func<string, int, int, TextEdit> change)
    {
        if (Vm is not { } vm) return;
        var text = BodyBox.Text ?? "";
        var edit = change(text, BodyBox.SelectionStart, BodyBox.SelectionEnd);
        vm.EntryBody = edit.Text;
        BodyBox.Text = edit.Text;
        BodyBox.SelectionStart = edit.SelectionStart;
        BodyBox.SelectionEnd = edit.SelectionEnd;
        BodyBox.Focus();
    }

    void OnBold(object? sender, RoutedEventArgs e) => Apply((t, s, x) => MarkdownEdit.Wrap(t, s, x, "**", "bold text"));
    void OnItalic(object? sender, RoutedEventArgs e) => Apply((t, s, x) => MarkdownEdit.Wrap(t, s, x, "*", "italic text"));
    void OnHeading(object? sender, RoutedEventArgs e) => Apply((t, s, x) => MarkdownEdit.PrefixLines(t, s, x, "## "));
    void OnList(object? sender, RoutedEventArgs e) => Apply((t, s, x) => MarkdownEdit.PrefixLines(t, s, x, "- "));
    void OnIndexTerm(object? sender, RoutedEventArgs e) =>
        Apply((t, s, x) => MarkdownEdit.Link(t, s, x, GuideLink.IndexMark, "term"));

    void OnPutBack(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is string markdown) InsertPicture(markdown);
    }

    void InsertPicture(string markdown) => Apply((t, s, x) => MarkdownEdit.Insert(t, s, x, markdown, ownLine: true));

    void OnRemoveCommunityGuide(object? sender, RoutedEventArgs e)
    {
        RemoveCommunityButton.Flyout?.Hide();
        Vm?.RemoveCommunityGuideCommand.Execute().Subscribe();
    }

    void OnGetSiteRevision(object? sender, RoutedEventArgs e)
    {
        GetRevisionButton.Flyout?.Hide();
        Vm?.GetSiteRevisionCommand.Execute().Subscribe();
    }

    void OnBodyKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Control) return;
        switch (e.Key)
        {
            case Key.B: OnBold(null, e); break;
            case Key.I: OnItalic(null, e); break;
            case Key.K: OnLink(null, e); break;
            case Key.V:
                // A picture on the clipboard becomes a picture in the guide; text pastes as usual.
                if (ClipboardImage.TryRead() is not { } bytes) return;
                _ = AddPictureAsync(bytes, "paste");
                break;
            default: return;
        }
        e.Handled = true;
    }

    async Task AddPictureAsync(byte[] bytes, string source)
    {
        if (Vm is not { } vm) return;
        try
        {
            var markdown = await vm.AddImageAsync(bytes, source);
            if (markdown != null) InsertPicture(markdown);
        }
        catch (Exception ex)
        {
            // Nothing awaits this from a key press or a drop, so a failure is said here or nowhere.
            vm.EditorMessage = "The picture could not be added: " + ex.Message;
        }
    }

    async void OnPickImage(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add pictures to this guide",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif" } },
            },
        });
        await AddFilesAsync(picked.Select(f => f.TryGetLocalPath()), "file");
    }

    async Task AddFilesAsync(IEnumerable<string?> paths, string source)
    {
        foreach (var path in paths)
        {
            if (path == null || !ClipboardImage.IsPictureFile(path)) continue;
            byte[] bytes;
            try
            {
                bytes = await File.ReadAllBytesAsync(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (Vm is { } vm) vm.EditorMessage = $"{Path.GetFileName(path)} could not be read: {ex.Message}";
                continue;
            }
            await AddPictureAsync(bytes, source);
        }
    }

    void OnBodyDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    async void OnBodyDrop(object? sender, DragEventArgs e)
    {
        var files = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).ToList();
        if (files == null || files.Count == 0) return;
        e.Handled = true;
        await AddFilesAsync(files, "drop");
    }

    // ---------------- tags ----------------

    void OnTagKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter && e.Key != Key.OemComma) return;
        Vm?.AddTagCommand.Execute().Subscribe();
        e.Handled = true;
    }

    void OnTagLostFocus(object? sender, RoutedEventArgs e) => Vm?.AddTagCommand.Execute().Subscribe();

    // ---------------- the link picker ----------------

    void OnLink(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        _linkChoices = vm.LinkChoices();
        LinkFilter.Text = "";
        LinkList.ItemsSource = _linkChoices;
        FlyoutBase.ShowAttachedFlyout(LinkButton);
        Dispatcher.UIThread.Post(() => LinkFilter.Focus(), DispatcherPriority.Background);
    }

    void OnLinkFilterChanged(object? sender, TextChangedEventArgs e)
    {
        var words = (LinkFilter.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        LinkList.ItemsSource = words.Length == 0
            ? _linkChoices
            : _linkChoices.Where(c => words.All(w =>
                c.Label.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                (c.Detail?.Contains(w, StringComparison.OrdinalIgnoreCase) ?? false))).ToList();
    }

    void OnLinkFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            LinkList.SelectedIndex = Math.Max(0, LinkList.SelectedIndex);
            LinkList.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            var typed = (LinkFilter.Text ?? "").Trim();
            if (MarkdownView.IsWebLink(typed)) InsertLink(typed, typed);
            else if ((LinkList.SelectedItem ?? LinkList.Items.Cast<object>().FirstOrDefault()) is LinkChoice choice) InsertLink(choice);
            e.Handled = true;
        }
    }

    void OnLinkListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || LinkList.SelectedItem is not LinkChoice choice) return;
        InsertLink(choice);
        e.Handled = true;
    }

    void OnLinkChosen(object? sender, TappedEventArgs e)
    {
        if (LinkList.SelectedItem is LinkChoice choice) InsertLink(choice);
    }

    void InsertLink(LinkChoice choice)
    {
        // An entry's row reads "2.1  Title"; the number is no part of the link's words.
        var label = choice.Label;
        var gap = label.IndexOf("  ", StringComparison.Ordinal);
        if (gap > 0 && gap < 12) label = label[(gap + 2)..];
        InsertLink(choice.Target, label);
    }

    void InsertLink(string target, string label)
    {
        FlyoutBase.GetAttachedFlyout(LinkButton)?.Hide();
        Apply((t, s, x) => MarkdownEdit.Link(t, s, x, target, label));
    }
}
