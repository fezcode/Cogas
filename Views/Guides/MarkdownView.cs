using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MdInline = Markdig.Syntax.Inlines.Inline;

namespace Cogas.Views.Guides;

/// <summary>
/// Draws an entry's Markdown with Cogas's own controls, so it takes its look from the
/// theme and nothing else. Follows the format's rules: no raw HTML, no remote
/// pictures, guide: links stay in the app, a link that leads nowhere is shown as such.
///
/// Every piece carries a class (md-p, md-h2, md-code…); the look is in MarkdownStyles.axaml.
/// A link is a coloured stretch of the text itself, so it sits on the line and wraps
/// with it; a click is matched to it by where in the text it landed.
/// </summary>
public sealed class MarkdownView : StackPanel
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

    /// <summary>The guide's folder; picture paths are resolved inside it and nowhere else.</summary>
    public static readonly StyledProperty<string?> BaseFolderProperty =
        AvaloniaProperty.Register<MarkdownView, string?>(nameof(BaseFolder));

    /// <summary>Says whether a guide: target leads somewhere. Without one, every such link is live.</summary>
    public static readonly StyledProperty<Func<string, bool>?> LinkCheckProperty =
        AvaloniaProperty.Register<MarkdownView, Func<string, bool>?>(nameof(LinkCheck));

    /// <summary>Run with the link's target when a link is activated.</summary>
    public static readonly StyledProperty<ICommand?> LinkCommandProperty =
        AvaloniaProperty.Register<MarkdownView, ICommand?>(nameof(LinkCommand));

    /// <summary>Run with a picture's full path when it is clicked.</summary>
    public static readonly StyledProperty<ICommand?> ImageCommandProperty =
        AvaloniaProperty.Register<MarkdownView, ICommand?>(nameof(ImageCommand));

    public string? Markdown { get => GetValue(MarkdownProperty); set => SetValue(MarkdownProperty, value); }
    public string? BaseFolder { get => GetValue(BaseFolderProperty); set => SetValue(BaseFolderProperty, value); }
    public Func<string, bool>? LinkCheck { get => GetValue(LinkCheckProperty); set => SetValue(LinkCheckProperty, value); }
    public ICommand? LinkCommand { get => GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }
    public ICommand? ImageCommand { get => GetValue(ImageCommandProperty); set => SetValue(ImageCommandProperty, value); }

    readonly Dictionary<string, Control> _anchors = new(StringComparer.Ordinal);
    readonly Dictionary<TextBlock, List<MarkdownLink>> _links = new();
    // Colour bindings on runs; released when the text is drawn again so old runs can be collected.
    readonly List<IDisposable> _runBindings = new();
    Dictionary<string, int> _anchorCounts = new(StringComparer.Ordinal);

    public MarkdownView() => Classes.Add("md");

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MarkdownProperty || change.Property == BaseFolderProperty ||
            change.Property == LinkCheckProperty)
            Render();
    }

    /// <summary>The links inside one drawn block of text, in order. A link that leads nowhere has no target.</summary>
    public IReadOnlyList<MarkdownLink> LinksIn(TextBlock block) =>
        _links.TryGetValue(block, out var list) ? list : Array.Empty<MarkdownLink>();

    MarkdownLink? LinkAt(TextBlock block, int position) =>
        LinksIn(block).FirstOrDefault(l => position >= l.Start && position < l.Start + l.Length);

    /// <summary>Follows the link at a character position of a block, if a live one is there.</summary>
    public bool Activate(TextBlock block, int position)
    {
        if (LinkAt(block, position) is not { Target: { } target } || LinkCommand is not { } command) return false;
        if (!command.CanExecute(target)) return false;
        command.Execute(target);
        return true;
    }

    /// <summary>The character under a point of a block, or -1 when the point is on no character.</summary>
    /// <remarks>
    /// The line is found here rather than with TextLayout.HitTestPoint: that says a point on
    /// any line after the first is outside the text, and it answers with the caret position,
    /// so the right half of a letter counts as the next one.
    /// </remarks>
    public static int PositionAt(TextBlock block, Point point)
    {
        var x = point.X - block.Padding.Left;
        var y = point.Y - block.Padding.Top;
        if (y < 0) return -1;
        foreach (var line in block.TextLayout.TextLines)
        {
            if (y >= line.Height)
            {
                y -= line.Height;
                continue;
            }
            if (x < line.Start || x >= line.Start + line.Width) return -1;
            return line.GetCharacterHitFromDistance(x).FirstCharacterIndex;
        }
        return -1;
    }

    void WatchPointer(TextBlock block)
    {
        block.PointerMoved += (_, e) =>
        {
            var live = LinkAt(block, PositionAt(block, e.GetPosition(block)))?.Target != null;
            block.Cursor = live ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        };
        block.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            if (Activate(block, PositionAt(block, e.GetPosition(block)))) e.Handled = true;
        };
    }

    /// <summary>The heading drawn for an anchor, so a reader can scroll to it.</summary>
    public Control? FindAnchor(string anchor) => _anchors.GetValueOrDefault(anchor);

    void Render()
    {
        Children.Clear();
        _anchors.Clear();
        _links.Clear();
        foreach (var binding in _runBindings) binding.Dispose();
        _runBindings.Clear();
        _anchorCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(Markdown)) return;
        RenderBlocks(GuideMarkdown.Parse(Markdown), this);
    }

    void RenderBlocks(IEnumerable<Block> blocks, Panel target)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    AddHeading(heading, target);
                    break;
                case ParagraphBlock paragraph:
                    AddInlines(paragraph.Inline, target, "md-p");
                    break;
                case ListBlock list:
                    AddList(list, target);
                    break;
                case QuoteBlock quote:
                    var inner = new StackPanel();
                    inner.Classes.Add("md-quote-body");
                    RenderBlocks(quote, inner);
                    var bar = new Border { Child = inner };
                    bar.Classes.Add("md-quote");
                    target.Children.Add(bar);
                    break;
                case CodeBlock code:
                    var text = new TextBlock { Text = code.Lines.ToString(), TextWrapping = TextWrapping.NoWrap };
                    text.Classes.Add("md-code-text");
                    var box = new Border
                    {
                        Child = new ScrollViewer
                        {
                            Content = text,
                            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                        },
                    };
                    box.Classes.Add("md-code");
                    target.Children.Add(box);
                    break;
                case ThematicBreakBlock:
                    var rule = new Border();
                    rule.Classes.Add("md-rule");
                    target.Children.Add(rule);
                    break;
                case ContainerBlock container:
                    RenderBlocks(container, target);
                    break;
                case LeafBlock leaf when leaf.Inline != null:
                    AddInlines(leaf.Inline, target, "md-p");
                    break;
            }
        }
    }

    void AddHeading(HeadingBlock heading, Panel target)
    {
        var text = GuideMarkdown.PlainText(heading.Inline).Trim();
        var before = target.Children.Count;
        AddInlines(heading.Inline, target, "md-h" + Math.Clamp(heading.Level, 1, 6));
        if (text.Length == 0 || target.Children.Count == before) return;

        // The same rule the outline uses, so its anchors land on these headings.
        var slug = GuideSlug.Of(text);
        var count = _anchorCounts[slug] = _anchorCounts.GetValueOrDefault(slug) + 1;
        var anchor = count == 1 ? slug : $"{slug}-{count}";
        var control = target.Children[before];
        control.Tag = anchor;
        _anchors[anchor] = control;
    }

    void AddList(ListBlock list, Panel target)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Classes.Add("md-list");
        var number = 1;
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out var start)) number = start;

        foreach (var item in list.OfType<ListItemBlock>())
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var row = grid.RowDefinitions.Count - 1;

            var marker = new TextBlock { Text = list.IsOrdered ? $"{number++}." : "•" };
            marker.Classes.Add("md-marker");
            Grid.SetRow(marker, row);
            grid.Children.Add(marker);

            var body = new StackPanel();
            body.Classes.Add("md-item");
            RenderBlocks(item, body);
            Grid.SetRow(body, row);
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);
        }
        target.Children.Add(grid);
    }

    /// <summary>
    /// One run of text. A picture ends the current text block and stands on its own
    /// line, since a picture in the middle of a sentence is never what was meant.
    /// </summary>
    void AddInlines(ContainerInline? inlines, Panel target, string cssClass)
    {
        if (inlines == null) return;
        TextBlock? current = null;
        var length = 0; // characters put into the current block so far

        void Add(Run run)
        {
            Text().Inlines!.Add(run);
            length += run.Text?.Length ?? 0;
        }

        void AddLinkRun(string label, string? target, FontWeight? weight, FontStyle? style)
        {
            var block = Text();
            var run = Styled(new Run(label), weight, style);
            if (target != null)
            {
                run.TextDecorations = TextDecorations.Underline;
                _runBindings.Add(run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Cyan")));
            }
            else
            {
                run.TextDecorations = TextDecorations.Strikethrough;
                _runBindings.Add(run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Dim")));
            }
            if (!_links.TryGetValue(block, out var list))
            {
                _links[block] = list = new List<MarkdownLink>();
                WatchPointer(block);
            }
            list.Add(new MarkdownLink(length, label.Length, target));
            Add(run);
        }

        TextBlock Text()
        {
            if (current != null) return current;
            length = 0;
            current = new TextBlock { TextWrapping = TextWrapping.Wrap };
            current.Classes.Add(cssClass);
            current.Inlines = new InlineCollection();
            target.Children.Add(current);
            return current;
        }

        void Walk(MdInline inline, FontWeight? weight, FontStyle? style)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    Add(Styled(new Run(literal.Content.ToString()), weight, style));
                    break;
                case CodeInline code:
                    var run = new Run(code.Content) { FontFamily = Mono };
                    _runBindings.Add(run.Bind(TextElement.BackgroundProperty, this.GetResourceObservable("SurfaceHover")));
                    Add(run);
                    break;
                case LineBreakInline br:
                    // A newline in a run breaks the line as a LineBreak would, and keeps positions countable.
                    Add(new Run(br.IsHard ? "\n" : " "));
                    break;
                case HtmlEntityInline entity:
                    Add(Styled(new Run(entity.Transcoded.ToString()), weight, style));
                    break;
                case AutolinkInline auto:
                    AddLinkRun(auto.Url, IsWebLink(auto.Url) ? auto.Url : null, weight, style);
                    break;
                case LinkInline { IsImage: true } image:
                    current = null;
                    target.Children.Add(Picture(image.Url ?? "", GuideMarkdown.PlainText(image)));
                    break;
                case LinkInline link:
                    AddLink(link, weight, style);
                    break;
                case EmphasisInline emphasis:
                    foreach (var child in emphasis)
                        Walk(child,
                            emphasis.DelimiterCount >= 2 ? FontWeight.Bold : weight,
                            emphasis.DelimiterCount == 1 || emphasis.DelimiterCount == 3 ? FontStyle.Italic : style);
                    break;
                case ContainerInline container:
                    foreach (var child in container) Walk(child, weight, style);
                    break;
            }
        }

        void AddLink(LinkInline link, FontWeight? weight, FontStyle? style)
        {
            var url = link.Url ?? "";
            var label = GuideMarkdown.PlainText(link);
            if (label.Length == 0) label = url;

            if (url == GuideLink.IndexMark)
            {
                // A marked term: it feeds the index and reads as ordinary text.
                foreach (var child in link) Walk(child, weight, style);
            }
            else if (GuideLink.IsGuideTarget(url))
            {
                var alive = GuideLink.Parse(url) != null && (LinkCheck?.Invoke(url) ?? true);
                AddLinkRun(label, alive ? url : null, weight, style);
            }
            else if (IsWebLink(url))
            {
                AddLinkRun(label, url, weight, style);
            }
            else
            {
                foreach (var child in link) Walk(child, weight, style);
            }
        }

        foreach (var inline in inlines) Walk(inline, null, null);
    }

    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New, monospace");

    static Run Styled(Run run, FontWeight? weight, FontStyle? style)
    {
        if (weight != null) run.FontWeight = weight.Value;
        if (style != null) run.FontStyle = style.Value;
        return run;
    }

    public static bool IsWebLink(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    Control Picture(string url, string alt)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out _))
            return Note(alt.Length > 0 ? $"A picture from the web is not shown: {alt}" : "A picture from the web is not shown.");

        // Only the guide's own media folder holds pictures, whatever a guide's text names.
        var path = BaseFolder != null ? GuideVault.MediaPath(BaseFolder, Uri.UnescapeDataString(url)) : null;
        var bitmap = path != null ? Decoded(path) : null;
        if (bitmap == null)
            return Note(alt.Length > 0 ? $"Missing picture: {alt}" : "Missing picture.");

        var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        var button = new Button
        {
            Content = new Border { Child = image, ClipToBounds = true, CornerRadius = new CornerRadius(8) },
            CommandParameter = path,
            MaxWidth = bitmap.PixelSize.Width,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        button.Classes.Add("md-image");
        button.Bind(Button.CommandProperty, this.GetObservable(ImageCommandProperty));
        if (alt.Length > 0) ToolTip.SetTip(button, alt);
        Avalonia.Automation.AutomationProperties.SetName(button, alt.Length > 0 ? alt : "Picture");
        return button;
    }

    // The preview redraws on every keystroke; a picture is read from disk once, not once per letter.
    static readonly Dictionary<string, (DateTime Written, long Length, Bitmap Bitmap)> Pictures = new(StringComparer.OrdinalIgnoreCase);

    static Bitmap? Decoded(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            if (Pictures.TryGetValue(path, out var kept) && kept.Written == file.LastWriteTimeUtc && kept.Length == file.Length)
                return kept.Bitmap;
            if (!GuideImages.Showable(path)) return null;

            using var stream = File.OpenRead(path);
            var bitmap = new Bitmap(stream);
            if (Pictures.Count >= 64) Pictures.Clear(); // dropped ones are freed when nothing shows them any more
            Pictures[path] = (file.LastWriteTimeUtc, file.Length, bitmap);
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }

    static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        note.Classes.Add("md-note");
        return note;
    }
}

/// <summary>A link inside a drawn block of text: where it is, and where it leads (null when nowhere).</summary>
public sealed record MarkdownLink(int Start, int Length, string? Target);
