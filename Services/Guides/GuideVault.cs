using System.Globalization;
using System.Text.RegularExpressions;
using Cogas.Models.Guides;
using Piml;
using PimlText = Piml.Piml;

namespace Cogas.Services.Guides;

public enum VaultProblem
{
    /// <summary>The folder is not there: moved, deleted, or on a drive that is unplugged.</summary>
    Missing,
    /// <summary>The folder exists but holds no vault.piml.</summary>
    NotAVault,
    /// <summary>Written by a newer Cogas. Never guessed at.</summary>
    NewerFormat,
    Unreadable,
}

public sealed class VaultException : Exception
{
    public VaultProblem Problem { get; }

    public VaultException(VaultProblem problem, string message) : base(message) => Problem = problem;
}

/// <summary>
/// The guides vault on disk, as docs/guide-format.md lays it out. The files are the
/// truth: nothing here caches, and every write keeps whatever a newer version or a
/// hand edit put in a file.
/// </summary>
public sealed partial class GuideVault
{
    public const int Format = 1;
    public const string DefaultFolderName = "CogasGuidesVault";

    static readonly PimlWriterOptions Options = new();

    readonly Action<string> _recycle;

    public string Root { get; }
    public GuideAuthor Author { get; private set; }

    string GamesDir => Path.Combine(Root, "games");

    GuideVault(string root, GuideAuthor author, Action<string>? recycle)
    {
        Root = root;
        Author = author;
        _recycle = recycle ?? GuideFiles.Recycle;
    }

    /// <summary>Makes <c>CogasGuidesVault</c> inside <paramref name="parent"/>, or opens the one already there.</summary>
    public static GuideVault Create(string parent, string authorName, Action<string>? recycle = null)
    {
        var root = Path.Combine(parent, DefaultFolderName);
        if (!File.Exists(Path.Combine(root, "vault.piml")))
        {
            Directory.CreateDirectory(Path.Combine(root, "games"));
            var vault = new PimlObject
            {
                { "format", Format },
                { "created", PimlRead.Date(Now()) },
                { "author", new PimlObject { { "name", Scalar(authorName.Trim()) } } },
            };
            GuideFiles.WriteAtomic(Path.Combine(root, "vault.piml"), PimlText.Write(vault, Options));
        }
        return Open(root, recycle);
    }

    public static GuideVault Open(string folder, Action<string>? recycle = null)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new VaultException(VaultProblem.Missing, "The vault folder cannot be found.");
        var file = Path.Combine(folder, "vault.piml");
        if (!File.Exists(file))
            throw new VaultException(VaultProblem.NotAVault, "That folder has no vault.piml, so it is not a guides vault.");

        PimlRead read;
        try
        {
            read = new PimlRead(PimlDocument.Parse(GuideFiles.ReadText(file)));
        }
        catch (PimlSyntaxException ex)
        {
            throw new VaultException(VaultProblem.Unreadable, $"vault.piml, line {ex.Line}: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new VaultException(VaultProblem.Unreadable, "vault.piml could not be read: " + ex.Message);
        }

        var format = PimlRead.Int(read.Root, "format");
        if (format == null)
            throw new VaultException(VaultProblem.Unreadable, "vault.piml does not say which format it is.");
        if (format > Format)
            throw new VaultException(VaultProblem.NewerFormat,
                $"This vault is format {format}; this version of Cogas reads up to format {Format}. Update Cogas to open it.");

        var author = PimlRead.Obj(read.Root, "author");
        return new GuideVault(Path.GetFullPath(folder),
            new GuideAuthor(read.Str(author, "name") ?? "", read.Str(author, "id")), recycle);
    }

    public bool Exists => File.Exists(Path.Combine(Root, "vault.piml"));

    public void SetAuthorName(string name)
    {
        var file = Path.Combine(Root, "vault.piml");
        var doc = PimlDocument.Parse(GuideFiles.ReadText(file));
        doc.Set(new[] { "author", "name" }, Scalar(name.Trim()));
        GuideFiles.WriteAtomic(file, doc.ToString());
        Author = Author with { Name = name.Trim() };
    }

    // ---- reading ----

    sealed class BadFile : Exception
    {
        public int? Line { get; }
        public BadFile(string message, int? line = null) : base(message) => Line = line;
    }

    public VaultSnapshot Scan()
    {
        var snapshot = new VaultSnapshot();
        if (!Directory.Exists(GamesDir)) return snapshot;
        var ids = new Dictionary<Guid, string>();

        foreach (var dir in Folders(GamesDir))
        {
            if (!File.Exists(Path.Combine(dir, "game.piml"))) continue;
            VaultGame game;
            try
            {
                game = ReadGame(dir);
            }
            catch (BadFile ex)
            {
                snapshot.Damaged.Add(new DamagedFile(dir, "game.piml", ex.Line, ex.Message));
                continue;
            }

            // The author's own guides first, so that of two folders with one id theirs is the guide.
            var folders = Folders(Path.Combine(dir, "guides")).Select(d => (Dir: d, Community: false))
                .Concat(Folders(Path.Combine(dir, "community")).Select(d => (Dir: d, Community: true)));
            foreach (var (guideDir, community) in folders)
            {
                if (!File.Exists(Path.Combine(guideDir, "guide.piml"))) continue;
                try
                {
                    var guide = ReadGuide(guideDir);
                    guide.IsCommunity = community;
                    if (!ids.TryAdd(guide.Id, guide.Title))
                    {
                        // Explorer copies and sync conflicts make these. Two folders with one id
                        // cannot both be the guide; the first found is, the other is shown as a problem.
                        game.Damaged.Add(new DamagedFile(guideDir, "guide.piml", null,
                            $"This folder has the same id as the guide \"{ids[guide.Id]}\". It is probably a copy: remove it, or give it an id of its own."));
                        continue;
                    }
                    guide.Game = game;
                    game.Guides.Add(guide);
                }
                catch (BadFile ex)
                {
                    game.Damaged.Add(new DamagedFile(guideDir, "guide.piml", ex.Line, ex.Message));
                }
            }
            snapshot.Games.Add(game);
        }
        return snapshot;
    }

    static IEnumerable<string> Folders(string parent)
    {
        try
        {
            return Directory.Exists(parent)
                ? Directory.GetDirectories(parent).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToArray()
                : Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    static PimlRead Load(string file)
    {
        PimlRead read;
        try
        {
            read = new PimlRead(PimlDocument.Parse(GuideFiles.ReadText(file)));
        }
        catch (PimlSyntaxException ex)
        {
            throw new BadFile(ex.Message, ex.Line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BadFile(ex.Message);
        }

        if (PimlRead.Int(read.Root, "format") is > Format and var newer)
            throw new BadFile($"Written in format {newer}, which is newer than this version of Cogas reads.");
        return read;
    }

    static VaultGame ReadGame(string dir)
    {
        var read = Load(Path.Combine(dir, "game.piml"));
        var id = GameId.Parse(read.Str(read.Root, "id")) ?? throw new BadFile("There is no valid game id in this file.");
        var game = new VaultGame
        {
            Folder = dir,
            Id = id,
            Title = read.Str(read.Root, "title") ?? Path.GetFileName(dir),
        };
        foreach (var item in PimlRead.Items(read.Root, "stores").OfType<PimlObject>())
        {
            var store = read.Str(item, "store");
            var storeId = read.Str(item, "id");
            if (store != null && storeId != null)
                game.Stores.Add(new StoreListing(store, storeId, read.Str(item, "title")));
        }
        return game;
    }

    static VaultGuide ReadGuide(string dir)
    {
        var read = Load(Path.Combine(dir, "guide.piml"));
        var root = read.Root;
        if (!Guid.TryParse(read.Str(root, "id"), out var id))
            throw new BadFile("There is no valid guide id in this file.");

        var author = PimlRead.Obj(root, "author");
        var played = PimlRead.Obj(root, "played on");
        var guide = new VaultGuide
        {
            Folder = dir,
            Id = id,
            Title = read.Str(root, "title") ?? "Untitled",
            Summary = read.Str(root, "summary"),
            Language = read.Str(root, "language") ?? "en",
            Author = new GuideAuthor(read.Str(author, "name") ?? "", read.Str(author, "id")),
            Created = PimlRead.Date(read.Str(root, "created")),
            Updated = PimlRead.Date(read.Str(root, "updated")),
            Revision = (int)Math.Clamp(PimlRead.Int(root, "revision") ?? 1, 1, int.MaxValue),
            PlayedOn = new PlayedOn(read.Str(played, "store"), read.Str(played, "store id"),
                read.Str(played, "edition"), read.Str(played, "game version")),
        };

        if (PimlRead.Obj(root, "origin") is { } origin &&
            read.Str(origin, "site") is { } site && read.Str(origin, "url") is { } url &&
            PimlRead.Int(origin, "published revision") is { } publishedRevision and >= 1)
        {
            guide.Origin = new GuideOrigin(site, url, (int)Math.Min(publishedRevision, int.MaxValue),
                PimlRead.Date(read.Str(origin, "published")), PimlRead.Bool(origin, "unpublished"));
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        // Ids written in the file are honoured first; only then are the missing ones made up,
        // so an entry without an id never takes one that a later entry already has.
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        ClaimIds(read, PimlRead.Items(root, "entries"), claimed, 0);
        guide.Entries = ReadEntries(read, PimlRead.Items(root, "entries"), used, claimed, 0);

        foreach (var item in PimlRead.Items(root, "media").OfType<PimlObject>())
        {
            var mediaId = read.Str(item, "id");
            var kind = read.Str(item, "kind");
            var file = read.Str(item, "file");
            if (mediaId == null || kind == null || file == null) continue;
            guide.Media.Add(new MediaItem
            {
                Id = mediaId,
                Kind = kind,
                File = file,
                Mime = read.Str(item, "mime") ?? "",
                Width = (int)Math.Clamp(PimlRead.Int(item, "width") ?? 0, 0, int.MaxValue),
                Height = (int)Math.Clamp(PimlRead.Int(item, "height") ?? 0, 0, int.MaxValue),
                Bytes = PimlRead.Int(item, "bytes") ?? 0,
                Sha256 = read.Str(item, "sha256") ?? "",
                Alt = read.Str(item, "alt"),
                Source = read.Str(item, "source"),
            });
        }

        // A file named twice, or one that is not an entry file at all, belongs to no entry.
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in guide.AllEntries)
            if (entry.File != null && (EntryPath(guide, entry) == null || !files.Add(entry.File.Replace('\\', '/'))))
                entry.File = null;
        return guide;
    }

    static void ClaimIds(PimlRead read, IEnumerable<PimlNode> items, HashSet<string> claimed, int depth)
    {
        if (depth > 32) return;
        foreach (var item in items.OfType<PimlObject>())
        {
            if (read.Str(item, "id") is { } id && GuideSlug.IsEntryId(id)) claimed.Add(id);
            ClaimIds(read, PimlRead.Items(item, "entries"), claimed, depth + 1);
        }
    }

    static List<GuideEntry> ReadEntries(PimlRead read, IEnumerable<PimlNode> items, HashSet<string> used,
        HashSet<string> claimed, int depth)
    {
        var list = new List<GuideEntry>();
        if (depth > 32) return list; // a file nested this deep is not a guide; stop rather than overflow
        foreach (var item in items.OfType<PimlObject>())
        {
            // An entry has to be addressable. One with no id, a malformed id, or an id
            // already taken gets the next free one; it is written back on the next save.
            var id = read.Str(item, "id");
            if (!GuideSlug.IsEntryId(id) || used.Contains(id!))
            {
                var n = 1;
                while (used.Contains("e" + n) || claimed.Contains("e" + n)) n++;
                id = "e" + n;
            }
            used.Add(id!);

            var entry = new GuideEntry
            {
                Id = id!,
                Title = read.Str(item, "title") ?? "Untitled",
                File = read.Str(item, "file"),
                Spoiler = PimlRead.Bool(item, "spoiler"),
                Tags = PimlRead.Items(item, "tags").Select(t => read.Text(t)).Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t!).ToList(),
            };
            entry.Children = ReadEntries(read, PimlRead.Items(item, "entries"), used, claimed, depth + 1);
            list.Add(entry);
        }
        return list;
    }

    /// <summary>
    /// Changes whenever a guide's text or structure changes on disk, so a reader can tell
    /// "nothing happened while I was away" from "read it again" without reading it again.
    /// </summary>
    public string Stamp()
    {
        long count = 0, ticks = 0, bytes = 0;
        void Add(string file)
        {
            var info = new FileInfo(file);
            if (!info.Exists) return;
            count++;
            ticks = unchecked(ticks * 31 + info.LastWriteTimeUtc.Ticks);
            bytes += info.Length;
        }
        try
        {
            Add(Path.Combine(Root, "vault.piml"));
            foreach (var game in Folders(GamesDir))
            {
                Add(Path.Combine(game, "game.piml"));
                foreach (var guide in Folders(Path.Combine(game, "guides")).Concat(Folders(Path.Combine(game, "community"))))
                {
                    Add(Path.Combine(guide, "guide.piml"));
                    var entries = Path.Combine(guide, "entries");
                    if (Directory.Exists(entries))
                        foreach (var file in Directory.EnumerateFiles(entries, "*.md").OrderBy(f => f, StringComparer.Ordinal))
                            Add(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "unreadable";
        }
        return $"{count}:{ticks}:{bytes}";
    }

    /// <summary>An entry's Markdown, or "" when it has no file or the file is gone.</summary>
    public string ReadEntry(VaultGuide guide, GuideEntry entry)
    {
        var path = EntryPath(guide, entry);
        if (path == null || !File.Exists(path)) return "";
        try
        {
            return GuideFiles.ReadText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>The full path of a media file, or null when it is missing or outside the guide.</summary>
    public static string? MediaPath(VaultGuide guide, string? relative)
    {
        var path = MediaPath(guide.Folder, relative);
        return path != null && File.Exists(path) ? path : null;
    }

    /// <summary>Where a media file would be, or null unless it is named inside the guide's media folder.</summary>
    public static string? MediaPath(string guideFolder, string? relative) =>
        relative != null && relative.Replace('\\', '/').StartsWith("media/", StringComparison.OrdinalIgnoreCase)
            ? GuideFiles.Inside(Path.Combine(guideFolder, "media"), relative.Replace('\\', '/')[6..])
            : null;

    /// <summary>
    /// Where an entry's text is, or null unless it names a .md file inside entries/.
    /// Anything else a guide.piml names (itself, a picture, another folder) is not an entry.
    /// </summary>
    public static string? EntryPath(VaultGuide guide, GuideEntry entry)
    {
        var file = entry.File?.Replace('\\', '/');
        if (file == null || !file.StartsWith("entries/", StringComparison.OrdinalIgnoreCase) ||
            !file.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;
        return GuideFiles.Inside(Path.Combine(guide.Folder, "entries"), file[8..]);
    }

    // ---- writing ----

    /// <summary>
    /// The game's folder, made if it is not there yet. Store listings are joined into an
    /// existing game.piml, never replaced. The returned game does not carry its guides.
    /// </summary>
    public VaultGame EnsureGame(GameId id, string title, IEnumerable<StoreListing> stores)
    {
        var folder = FindGameFolder(id);
        VaultGame game;
        if (folder != null)
        {
            game = ReadGame(folder);
        }
        else
        {
            folder = GuideFiles.UniqueChild(GamesDir, GuideSlug.GameFolder(title, id));
            Directory.CreateDirectory(Path.Combine(folder, "guides"));
            game = new VaultGame { Folder = folder, Id = id, Title = title };
        }

        foreach (var s in stores)
            if (game.Stores.All(known => known.Key != s.Key))
                game.Stores.Add(s);
        WriteGame(game);
        return game;
    }

    string? FindGameFolder(GameId id)
    {
        foreach (var dir in Folders(GamesDir))
        {
            if (!File.Exists(Path.Combine(dir, "game.piml"))) continue;
            try
            {
                if (ReadGame(dir).Id == id) return dir;
            }
            catch (BadFile)
            {
            }
        }
        return null;
    }

    void WriteGame(VaultGame game)
    {
        var path = Path.Combine(game.Folder, "game.piml");
        var old = File.Exists(path) ? PimlDocument.Parse(GuideFiles.ReadText(path)) : null;

        var oldStores = new Dictionary<string, PimlObject>(StringComparer.Ordinal);
        if (old != null)
        {
            var read = new PimlRead(old);
            foreach (var item in PimlRead.Items(old.Root, "stores").OfType<PimlObject>())
                oldStores.TryAdd(read.Str(item, "store") + ":" + read.Str(item, "id"), item);
        }

        var stores = new PimlArray();
        foreach (var s in game.Stores)
        {
            var o = oldStores.TryGetValue(s.Key, out var existing) ? (PimlObject)PimlRead.Clone(existing) : new PimlObject();
            o.Set("store", Scalar(s.Store));
            o.Set("id", Scalar(s.Id));
            Put(o, "title", s.Title);
            stores.Add(o);
        }

        var fresh = new PimlObject
        {
            { "format", Format },
            { "id", Scalar(game.Id.Value) },
            { "title", Scalar(game.Title) },
        };
        if (stores.Count > 0) fresh.Add("stores", stores);
        Apply(path, old, fresh, new[] { "format", "id", "title", "stores" });
    }

    public VaultGuide CreateGuide(VaultGame game, string title, PlayedOn playedOn)
    {
        var id = Guid.NewGuid();
        var folder = GuideFiles.UniqueChild(Path.Combine(game.Folder, "guides"), GuideSlug.GuideFolder(title, id));
        Directory.CreateDirectory(Path.Combine(folder, "entries"));
        Directory.CreateDirectory(Path.Combine(folder, "media"));
        var now = Now();
        var guide = new VaultGuide
        {
            Folder = folder,
            Id = id,
            Title = title,
            Author = Author,
            Created = now,
            Updated = now,
            PlayedOn = playedOn,
            Game = game,
        };
        SaveGuide(guide, touch: false);
        game.Guides.Add(guide);
        return guide;
    }

    static readonly string[] GuideKeys =
    {
        "format", "id", "title", "summary", "language", "author", "created", "updated",
        "revision", "played on", "entries", "media", "origin",
    };

    /// <summary>
    /// Writes guide.piml. Only keys whose value changed are rewritten, so comments, key
    /// order and anything this version does not understand stay exactly as they were.
    /// </summary>
    public void SaveGuide(VaultGuide guide, bool touch = true)
    {
        RequireFolder(guide);
        if (touch && guide.IsCommunity) throw new InvalidOperationException("A guide from the site is not edited here.");
        if (touch)
        {
            guide.Updated = Now();
            // A published revision is never changed: the first edit after it is the next one (format 5).
            if (guide.Origin is { } published && guide.Revision <= published.PublishedRevision)
                guide.Revision = published.PublishedRevision + 1;
        }
        var path = Path.Combine(guide.Folder, "guide.piml");
        var old = File.Exists(path) ? PimlDocument.Parse(GuideFiles.ReadText(path)) : null;
        var oldRoot = old?.Root;
        var read = old != null ? new PimlRead(old) : null;

        var fresh = new PimlObject
        {
            { "format", Format },
            { "id", guide.IdText },
            { "title", Scalar(guide.Title) },
        };
        if (!string.IsNullOrWhiteSpace(guide.Summary)) fresh.Add("summary", Scalar(guide.Summary!));
        fresh.Add("language", Scalar(guide.Language));

        var author = PimlRead.Obj(oldRoot, "author") is { } oldAuthor ? (PimlObject)PimlRead.Clone(oldAuthor) : new PimlObject();
        author.Set("name", Scalar(guide.Author.Name));
        Put(author, "id", guide.Author.Id);
        fresh.Add("author", author);

        fresh.Add("created", PimlRead.Date(guide.Created));
        fresh.Add("updated", PimlRead.Date(guide.Updated));
        fresh.Add("revision", guide.Revision);

        var played = PimlRead.Obj(oldRoot, "played on") is { } oldPlayed ? (PimlObject)PimlRead.Clone(oldPlayed) : new PimlObject();
        Put(played, "store", guide.PlayedOn.Store);
        Put(played, "store id", guide.PlayedOn.StoreId);
        Put(played, "edition", guide.PlayedOn.Edition);
        Put(played, "game version", guide.PlayedOn.GameVersion);
        if (played.Count > 0) fresh.Add("played on", played);

        var oldEntries = new Dictionary<string, PimlObject>(StringComparer.Ordinal);
        if (read != null) IndexEntries(read, PimlRead.Items(oldRoot, "entries"), oldEntries);
        fresh.Add("entries", BuildEntries(guide.Entries, oldEntries));

        if (guide.Origin is { } o6)
        {
            var origin = PimlRead.Obj(oldRoot, "origin") is { } oldOrigin ? (PimlObject)PimlRead.Clone(oldOrigin) : new PimlObject();
            origin.Set("site", Scalar(o6.Site));
            origin.Set("url", Scalar(o6.Url));
            origin.Set("published revision", o6.PublishedRevision);
            origin.Set("published", PimlRead.Date(o6.Published));
            if (o6.Unpublished) origin.Set("unpublished", true);
            else origin.Remove("unpublished");
            fresh.Add("origin", origin);
        }

        var media = new PimlArray();
        var oldMedia = new Dictionary<string, PimlObject>(StringComparer.Ordinal);
        var unreadable = new List<PimlNode>();
        foreach (var item in PimlRead.Items(oldRoot, "media"))
        {
            if (item is PimlObject o && read!.Str(o, "id") is { } mediaId && read.Str(o, "kind") != null && read.Str(o, "file") != null)
                oldMedia.TryAdd(mediaId, o);
            else
                unreadable.Add(item); // not ours to understand, and not ours to drop
        }
        foreach (var m in guide.Media)
        {
            var o = oldMedia.TryGetValue(m.Id, out var existing) ? (PimlObject)PimlRead.Clone(existing) : new PimlObject();
            o.Set("id", Scalar(m.Id));
            o.Set("kind", Scalar(m.Kind));
            o.Set("file", Scalar(m.File));
            o.Set("mime", Scalar(m.Mime));
            o.Set("width", m.Width);
            o.Set("height", m.Height);
            o.Set("bytes", m.Bytes);
            o.Set("sha256", Scalar(m.Sha256));
            Put(o, "alt", m.Alt);
            Put(o, "source", m.Source);
            media.Add(o);
        }
        foreach (var item in unreadable) media.Add(PimlRead.Clone(item));
        fresh.Add("media", media);

        Apply(path, old, fresh, GuideKeys);
    }

    static void IndexEntries(PimlRead read, IEnumerable<PimlNode> items, Dictionary<string, PimlObject> byId)
    {
        foreach (var item in items.OfType<PimlObject>())
        {
            if (read.Str(item, "id") is { } id) byId.TryAdd(id, item);
            IndexEntries(read, PimlRead.Items(item, "entries"), byId);
        }
    }

    static PimlArray BuildEntries(List<GuideEntry> entries, Dictionary<string, PimlObject> old)
    {
        var array = new PimlArray();
        foreach (var e in entries)
        {
            var o = old.TryGetValue(e.Id, out var existing) ? (PimlObject)PimlRead.Clone(existing) : new PimlObject();
            o.Set("id", Scalar(e.Id));
            o.Set("title", Scalar(e.Title));
            Put(o, "file", e.File);
            if (e.Spoiler) o.Set("spoiler", true);
            else if (PimlRead.Bool(o, "spoiler")) o.Remove("spoiler");

            if (e.Tags.Count > 0)
            {
                var tags = new PimlArray();
                foreach (var t in e.Tags) tags.Add(Scalar(t));
                o.Set("tags", tags);
            }
            else
            {
                o.Remove("tags");
            }

            if (e.Children.Count > 0) o.Set("entries", BuildEntries(e.Children, old));
            else o.Remove("entries");
            array.Add(o);
        }
        return array;
    }

    /// <summary>Brings the file at <paramref name="path"/> to <paramref name="fresh"/>, touching only what differs.</summary>
    static void Apply(string path, PimlDocument? old, PimlObject fresh, string[] knownKeys)
    {
        if (old == null)
        {
            GuideFiles.WriteAtomic(path, PimlText.Write(fresh, Options));
            return;
        }

        var before = old.ToString();
        foreach (var key in knownKeys)
        {
            var current = old.Get(key);
            if (fresh.TryGetValue(key, out var wanted))
            {
                if (current == null || !PimlNode.DeepEquals(current, wanted)) old.Set(key, wanted);
            }
            else if (current != null)
            {
                old.Remove(key);
            }
        }
        var after = old.ToString();
        if (after != before) GuideFiles.WriteAtomic(path, after);
    }

    static void Put(PimlObject o, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) o.Remove(key);
        else o.Set(key, Scalar(value.Trim()));
    }

    /// <summary>
    /// The node for a piece of text. A whole number is written as one, so files read
    /// as the format's examples do (<c>(id) 1145360</c>); everything else is a string,
    /// which the writer quotes whenever it would otherwise be read back as something else.
    /// </summary>
    static PimlNode Scalar(string text)
    {
        if (WholeNumber().IsMatch(text) &&
            long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) &&
            n.ToString(CultureInfo.InvariantCulture) == text) // "-0" is not the number 0
            return new PimlInteger(n);
        if (Decimal().IsMatch(text) &&
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) &&
            d.ToString("R", CultureInfo.InvariantCulture) == text)
            return new PimlFloat(d);
        return new PimlString(text);
    }

    [GeneratedRegex("^-?(0|[1-9][0-9]*)$")]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)\.[0-9]+$")]
    private static partial Regex Decimal();

    /// <summary>
    /// Writes an entry's Markdown, giving the entry a file first if it has none. The
    /// caller saves the guide afterwards so a newly assigned file name is recorded.
    /// </summary>
    public void WriteEntry(VaultGuide guide, GuideEntry entry, string markdown)
    {
        if (guide.IsCommunity) throw new InvalidOperationException("A guide from the site is not edited here.");
        RequireFolder(guide);
        var path = EntryPath(guide, entry);
        if (path == null)
        {
            var ordinal = guide.AllEntries
                .Select(e => EntryNumber().Match(e.File ?? ""))
                .Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .DefaultIfEmpty(0).Max() + 1;
            string relative;
            do
            {
                relative = GuideSlug.EntryFile(ordinal++, entry.Title);
                path = Path.Combine(guide.Folder, relative.Replace('/', Path.DirectorySeparatorChar));
            } while (File.Exists(path));
            entry.File = relative;
        }

        if (File.Exists(path) && GuideFiles.ReadText(path) == markdown) return;
        GuideFiles.WriteAtomic(path, markdown);
    }

    [GeneratedRegex(@"^entries/(\d{1,6})-")]
    private static partial Regex EntryNumber();

    /// <summary>
    /// A guide whose folder was deleted or moved while it was open is not quietly
    /// written back: the editor keeps the text and says the save failed.
    /// </summary>
    static void RequireFolder(VaultGuide guide)
    {
        if (!Directory.Exists(guide.Folder))
            throw new DirectoryNotFoundException($"The folder of \"{guide.Title}\" is no longer there.");
    }

    public MediaItem AddMedia(VaultGuide guide, ProcessedImage image, string? alt, string? source)
    {
        RequireFolder(guide);
        var relative = "media/" + image.FileName;
        var full = Path.Combine(guide.Folder, "media", image.FileName);
        if (!File.Exists(full)) GuideFiles.WriteAtomic(full, image.Bytes);

        var known = guide.Media.FirstOrDefault(m => m.File == relative);
        if (known != null) return known;

        var ids = guide.Media.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var n = ids.Count + 1;
        while (ids.Contains("m" + n)) n++;
        var item = new MediaItem
        {
            Id = "m" + n,
            Kind = "image",
            File = relative,
            Mime = image.Mime,
            Width = image.Width,
            Height = image.Height,
            Bytes = image.Bytes.LongLength,
            Sha256 = image.Sha256,
            Alt = string.IsNullOrWhiteSpace(alt) ? null : alt.Trim(),
            Source = source,
        };
        guide.Media.Add(item);
        SaveGuide(guide);
        return item;
    }

    public void RemoveMedia(VaultGuide guide, MediaItem item)
    {
        if (MediaPath(guide.Folder, item.File) is { } path && File.Exists(path)) _recycle(path);
        guide.Media.Remove(item);
        SaveGuide(guide);
    }

    /// <summary>
    /// Puts a revision from the site in the guide's place: the package is unpacked beside
    /// it and checked to be this guide, the old folder goes to the Recycle Bin, and the
    /// new one takes its name. The game's own file is left as it is in the vault.
    /// </summary>
    public VaultGuide ReplaceGuide(VaultGuide guide, byte[] package, GuideOrigin origin)
    {
        var folder = guide.Folder;
        // Unpacked beside the game's guides folder, not inside it, so a scan never sees two copies of one guide.
        var gameFolder = Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!;
        var incoming = Path.Combine(gameFolder, ".incoming-" + Guid.NewGuid().ToString("N")[..8]);
        VaultGuide fresh;
        var binned = false;
        try
        {
            GuidePackage.Unpack(package, incoming);
            try
            {
                fresh = ReadGuide(incoming);
            }
            catch (BadFile ex)
            {
                throw new InvalidDataException("The site's package could not be read: " + ex.Message);
            }
            if (fresh.Id != guide.Id) throw new InvalidDataException("The site sent a different guide than the one asked for.");
            File.Delete(Path.Combine(incoming, "game.piml"));

            if (Directory.Exists(folder)) _recycle(folder);
            if (Directory.Exists(folder)) throw new IOException("The old copy could not be moved to the Recycle Bin.");
            binned = true;
            MoveWithPatience(incoming, folder);
        }
        catch (Exception ex)
        {
            // Once the old copy is in the bin, the unpacked one is the only copy here: it stays.
            if (binned)
                throw new IOException($"The site's revision was unpacked to {incoming} but could not be moved into place ({ex.Message}). " +
                                      "Rename that folder by hand, or restore the old copy from the Recycle Bin.");
            try { if (Directory.Exists(incoming)) Directory.Delete(incoming, true); } catch { }
            throw;
        }

        try { fresh = ReadGuide(folder); }
        catch (BadFile ex) { throw new IOException("The site's revision was put in place but could not be read back: " + ex.Message); }
        fresh.Game = guide.Game;
        fresh.IsCommunity = guide.IsCommunity;
        fresh.Origin = origin;
        SaveGuide(fresh, touch: false);
        if (guide.Game != null)
        {
            var at = guide.Game.Guides.IndexOf(guide);
            if (at >= 0) guide.Game.Guides[at] = fresh;
        }
        return fresh;
    }

    /// <summary>
    /// Stores someone else's guide, downloaded from the site, under the game's community
    /// folder (format 6). A revision already there is replaced and goes to the Recycle Bin.
    /// The package must be the guide that was asked for, and never one of the author's own.
    /// </summary>
    /// <param name="asOwn">The signed-in account wrote it: it goes under guides/ as the author's own, to edit.</param>
    public VaultGuide AddCommunityGuide(VaultGame game, byte[] package, GuideOrigin origin, Guid expected, bool asOwn = false)
    {
        var incoming = Path.Combine(game.Folder, ".incoming-" + Guid.NewGuid().ToString("N")[..8]);
        string target;
        var binned = false;
        try
        {
            GuidePackage.Unpack(package, incoming);
            VaultGuide read;
            try
            {
                read = ReadGuide(incoming);
            }
            catch (BadFile ex)
            {
                throw new InvalidDataException("The site's package could not be read: " + ex.Message);
            }
            if (read.Id != expected) throw new InvalidDataException("The site sent a different guide than the one asked for.");
            File.Delete(Path.Combine(incoming, "game.piml"));

            string? existing = null;
            foreach (var gameDir in Folders(GamesDir))
            {
                foreach (var dir in Folders(Path.Combine(gameDir, "guides")))
                    if (IdOf(dir) == expected)
                        throw new InvalidDataException("This guide is already in the vault as one of your own.");
                foreach (var dir in Folders(Path.Combine(gameDir, "community")))
                    if (IdOf(dir) == expected)
                        existing = dir;
            }

            var community = Path.Combine(game.Folder, asOwn ? "guides" : "community");
            Directory.CreateDirectory(community);
            if (existing != null)
            {
                _recycle(existing);
                if (Directory.Exists(existing)) throw new IOException("The older copy could not be moved to the Recycle Bin.");
                binned = true;
            }
            target = GuideFiles.UniqueChild(community, GuideSlug.GuideFolder(read.Title, read.Id));
            MoveWithPatience(incoming, target);
        }
        catch (Exception ex)
        {
            if (binned)
                throw new IOException($"The guide was unpacked to {incoming} but could not be moved into place ({ex.Message}). " +
                                      "Download it again, or restore the older copy from the Recycle Bin.");
            try { if (Directory.Exists(incoming)) Directory.Delete(incoming, true); } catch { }
            throw;
        }

        VaultGuide guide;
        try { guide = ReadGuide(target); }
        catch (BadFile ex) { throw new IOException("The guide was stored but could not be read back: " + ex.Message); }
        guide.Game = game;
        guide.IsCommunity = !asOwn;
        guide.Origin = origin;
        SaveGuide(guide, touch: false);
        return guide;

        static Guid? IdOf(string dir)
        {
            try { return File.Exists(Path.Combine(dir, "guide.piml")) ? ReadGuide(dir).Id : null; }
            catch (BadFile) { return null; }
        }
    }

    /// <summary>A scanner or indexer may hold a fresh folder for a moment; a few tries get past it.</summary>
    static void MoveWithPatience(string from, string to)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(150 * (attempt + 1));
            }
        }
    }

    public void DeleteGuide(VaultGuide guide)
    {
        if (Directory.Exists(guide.Folder)) _recycle(guide.Folder);
        guide.Game?.Guides.Remove(guide);
    }

    /// <summary>Removes an entry and everything under it; their files go to the Recycle Bin.</summary>
    public void DeleteEntry(VaultGuide guide, GuideEntry entry)
    {
        foreach (var e in entry.SelfAndDescendants())
            if (EntryPath(guide, e) is { } path && File.Exists(path))
                _recycle(path);
        guide.SiblingsOf(entry).Remove(entry);
        SaveGuide(guide);
    }

    /// <summary>Renames the guide's folder after a title change. Left alone if anything holds it open.</summary>
    public void TidyFolder(VaultGuide guide)
    {
        var desired = GuideSlug.GuideFolder(guide.Title, guide.Id);
        var parent = Path.GetDirectoryName(guide.Folder)!;
        var name = Path.GetFileName(guide.Folder);
        if (name == desired || name.StartsWith(desired + "-", StringComparison.Ordinal)) return;
        try
        {
            var target = GuideFiles.UniqueChild(parent, desired);
            Directory.Move(guide.Folder, target);
            guide.Folder = target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The name is for people; the next tidy will catch up.
        }
    }

    /// <summary>
    /// Gives a game a new id. If another folder already has that id the two are merged
    /// into it, since two folders never share one game. Rescan afterwards: paths change.
    /// </summary>
    public void RemapGame(VaultGame game, GameId newId)
    {
        if (game.Id == newId) return;
        var target = FindGameFolder(newId);
        if (target != null && !string.Equals(target, game.Folder, StringComparison.OrdinalIgnoreCase))
        {
            var other = ReadGame(target);
            foreach (var kind in new[] { "guides", "community" })
            {
                var into = Path.Combine(other.Folder, kind);
                var from = Folders(Path.Combine(game.Folder, kind)).ToList();
                if (from.Count > 0 || kind == "guides") Directory.CreateDirectory(into);
                foreach (var dir in from)
                    Directory.Move(dir, GuideFiles.UniqueChild(into, Path.GetFileName(dir)));
            }

            foreach (var s in ReadGame(game.Folder).Stores)
                if (other.Stores.All(known => known.Key != s.Key))
                    other.Stores.Add(s);
            WriteGame(other);
            _recycle(game.Folder);
            return;
        }

        game.Id = newId;
        WriteGame(game);
        var renamed = GuideFiles.UniqueChild(GamesDir, GuideSlug.GameFolder(game.Title, newId));
        try
        {
            Directory.Move(game.Folder, renamed);
            game.Folder = renamed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // game.piml already carries the new id, which is what readers go by.
        }
    }

    static DateTime Now()
    {
        var now = DateTime.UtcNow;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
    }
}
