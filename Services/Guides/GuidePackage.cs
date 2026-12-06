using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Cogas.Models.Guides;

namespace Cogas.Services.Guides;

/// <summary>Something that would make the site refuse a guide, said before anything is sent.</summary>
public sealed record PublishProblem(string Message, string? EntryId = null);

public sealed record PackageSummary(int Entries, int Pictures, long Bytes);

/// <summary>
/// The .cogasguide package (format section 6): a plain zip holding guide.piml, game.piml,
/// the entry files the outline names and the media the guide lists, byte for byte.
/// </summary>
public static partial class GuidePackage
{
    public const int MaxEntryBytes = 256 * 1024;
    public const long MaxTextBytes = 8_000_000;
    public const int MaxFiles = 600;
    public const long MaxUncompressedBytes = 220_000_000;
    public const long MaxUploadBytes = 230_000_000;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}$")]
    private static partial Regex EntryId();

    /// <summary>The checks the site makes, made here first, where the answer can name the entry.</summary>
    public static List<PublishProblem> Check(VaultGuide guide, GuideProfile profile, string accountId)
    {
        var problems = new List<PublishProblem>();
        void Add(string message, GuideEntry? entry = null) => problems.Add(new PublishProblem(message, entry?.Id));

        if (guide.Game == null || guide.Game.Id.IsLocal)
            Add("This game has no match on Wikidata yet, and the site only takes guides for games it can look up there. Use \"Wrong game?\" to pick the game.");
        else if (!File.Exists(Path.Combine(guide.Game.Folder, "game.piml")))
            Add("The game's file (game.piml) is missing from the vault.");

        if (!string.IsNullOrEmpty(guide.Author.Id) && guide.Author.Id != accountId)
            Add("This guide belongs to another account on the site, so it cannot be published from this one.");

        var entries = guide.AllEntries.ToList();
        if (entries.Count == 0) Add("The guide has no entries.");
        if (entries.Count > profile.MaxEntries) Add($"A guide holds at most {profile.MaxEntries} entries; this one has {entries.Count}.");

        var media = new Dictionary<string, MediaItem>(StringComparer.Ordinal);
        foreach (var item in guide.Media)
            if (!media.TryAdd(item.File.Replace('\\', '/'), item))
                Add($"The guide lists the picture {item.File} twice. Remove one of them from guide.piml.");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long text = 0;
        foreach (var entry in entries)
        {
            if (!EntryId().IsMatch(entry.Id))
                Add($"The entry \"{entry.Title}\" has the id \"{entry.Id}\"; ids are lower-case letters, digits and hyphens, 32 at most.", entry);
            if (guide.DepthOf(entry) > profile.MaxDepth)
                Add($"\"{entry.Title}\" is nested too deep: {profile.MaxDepth} levels at most.", entry);
            if (entry.File == null) continue;

            var path = GuideVault.EntryPath(guide, entry);
            if (path == null)
            {
                Add($"\"{entry.Title}\" names a file that is not a .md file under entries/.", entry);
                continue;
            }
            if (!files.Add(entry.File.Replace('\\', '/')))
            {
                Add($"\"{entry.Title}\" uses the same file as another entry.", entry);
                continue;
            }
            if (!File.Exists(path))
            {
                Add($"The text of \"{entry.Title}\" is missing from the vault ({entry.File}).", entry);
                continue;
            }

            var size = new FileInfo(path).Length;
            text += size;
            if (size > MaxEntryBytes)
            {
                Add($"\"{entry.Title}\" is {size / 1024} KB of text; an entry holds at most 256 KB.", entry);
                continue;
            }

            foreach (var link in GuideMarkdown.Links(GuideFiles.ReadText(path)).Where(l => l.IsImage))
            {
                if (Uri.TryCreate(link.Target, UriKind.Absolute, out _)) continue; // shown as its caption on the site
                if (!media.ContainsKey(Uri.UnescapeDataString(link.Target)))
                    Add($"\"{entry.Title}\" shows a picture the guide does not hold: {link.Target}.", entry);
            }
        }
        if (text > MaxTextBytes) Add("The guide's text is over 8 MB in total.");

        var pictures = guide.Media.Where(m => m.IsImage).ToList();
        if (guide.Media.Count > profile.MaxMediaItems)
            Add($"A guide holds at most {profile.MaxMediaItems} pictures; this one has {guide.Media.Count}.");
        long bytes = text;
        foreach (var item in guide.Media)
        {
            if (!item.IsImage || !profile.Mimes.Contains(item.Mime))
            {
                Add($"{item.File} is not a kind of media the site takes (WebP or JPEG pictures).");
                continue;
            }
            var path = GuideVault.MediaPath(guide, item.File);
            if (path == null)
            {
                Add($"The picture {item.File} is missing from the vault.");
                continue;
            }

            var data = File.ReadAllBytes(path);
            bytes += data.LongLength;
            if (data.Length > profile.MaxFileBytes)
                Add($"The picture {item.File} is over {profile.MaxFileBytes / 1024} KB.");
            else if (item.Sha256.Length != 64 || !Convert.ToHexString(SHA256.HashData(data)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                Add($"The picture {item.File} was changed outside Cogas. Remove it from the guide and add it again.");
            else if (item.Width > profile.MaxWidth || item.Height > profile.MaxHeight)
                Add($"The picture {item.File} is larger than {profile.MaxWidth} x {profile.MaxHeight}.");
            else if (!(item.Mime == "image/jpeg" ? GuideImages.IsCleanJpeg(data) : GuideImages.IsCleanWebp(data)))
                Add($"The picture {item.File} carries extra data (such as where it was taken). Remove it from the guide and add it again.");
        }

        if (2 + files.Count + guide.Media.Count > MaxFiles) Add($"A package holds at most {MaxFiles} files.");
        if (bytes > MaxUncompressedBytes) Add("The guide is over 220 MB in total.");
        return problems;
    }

    /// <summary>What Publish would send, for the confirmation.</summary>
    public static PackageSummary Summarize(VaultGuide guide)
    {
        long bytes = 0;
        foreach (var path in Files(guide).Select(f => f.Path))
            if (File.Exists(path)) bytes += new FileInfo(path).Length;
        return new PackageSummary(guide.AllEntries.Count(), guide.Media.Count(m => m.IsImage), bytes);
    }

    /// <summary>The package's files as (name in the zip, path on disk), the two PIML files first.</summary>
    static IEnumerable<(string Name, string Path)> Files(VaultGuide guide)
    {
        yield return ("guide.piml", Path.Combine(guide.Folder, "guide.piml"));
        if (guide.Game != null) yield return ("game.piml", Path.Combine(guide.Game.Folder, "game.piml"));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in guide.AllEntries)
            if (entry.File != null && GuideVault.EntryPath(guide, entry) is { } path && seen.Add(entry.File.Replace('\\', '/')))
                yield return (entry.File.Replace('\\', '/'), path);
        foreach (var item in guide.Media)
            if (GuideVault.MediaPath(guide.Folder, item.File) is { } path && seen.Add(item.File.Replace('\\', '/')))
                yield return (item.File.Replace('\\', '/'), path);
    }

    /// <summary>
    /// The package as bytes. Text is deflated, pictures are stored as they are. .NET writes
    /// zip64 records only past 4 GB or 65,535 files, far beyond what a package may hold.
    /// </summary>
    public static byte[] Build(VaultGuide guide)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, path) in Files(guide))
            {
                var level = name.StartsWith("media/", StringComparison.Ordinal) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
                var entry = archive.CreateEntry(name, level);
                entry.LastWriteTime = new DateTimeOffset(guide.Updated == DateTime.MinValue ? DateTime.UtcNow : guide.Updated, TimeSpan.Zero);
                using var target = entry.Open();
                using var source = File.OpenRead(path);
                source.CopyTo(target);
            }
        }
        return stream.ToArray();
    }

    /// <summary>
    /// Unpacks a package from the site into <paramref name="folder"/>, which must not exist
    /// yet. The package is checked as untrusted: only the two files and two folders, no path
    /// that leaves them, no name twice, sizes counted while reading. Nothing is left behind
    /// when it is refused.
    /// </summary>
    public static void Unpack(byte[] zip, string folder)
    {
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException($"{folder} already exists.");
        var temp = folder + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            ZipArchive archive;
            try
            {
                archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            }
            catch (InvalidDataException)
            {
                throw new InvalidDataException("The package is not a zip file.");
            }

            using (archive)
            {
                if (archive.Entries.Count > MaxFiles) throw new InvalidDataException("The package holds too many files.");
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                // A zip may list its folders as entries of their own; they hold nothing and are passed over.
                var files = archive.Entries.Where(e => !(e.FullName.EndsWith('/') && e.Length == 0 && AllowedName(e.FullName.TrimEnd('/') + "/x"))).ToList();
                foreach (var entry in files)
                    if (!AllowedName(entry.FullName) || !names.Add(entry.FullName))
                        throw new InvalidDataException($"The package holds a file it should not: {entry.FullName}");
                if (!names.Contains("guide.piml") || !names.Contains("game.piml"))
                    throw new InvalidDataException("The package has no guide.piml or game.piml.");

                Directory.CreateDirectory(temp);
                long total = 0;
                var buffer = new byte[81920];
                foreach (var entry in files)
                {
                    var path = GuideFiles.Inside(temp, entry.FullName)
                               ?? throw new InvalidDataException($"The package holds a file it should not: {entry.FullName}");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var source = entry.Open();
                    using var target = File.Create(path);
                    int read;
                    while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > MaxUncompressedBytes) throw new InvalidDataException("The package is larger than a guide may be.");
                        target.Write(buffer, 0, read);
                    }
                }
            }
            Directory.Move(temp, folder);
        }
        catch
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
            throw;
        }
    }

    static bool AllowedName(string name)
    {
        if (name is "guide.piml" or "game.piml") return true;
        if (name.Contains('\\') || name.Contains(':') || name.StartsWith('/') || name.EndsWith('/')) return false;
        var parts = name.Split('/');
        if (parts.Length < 2 || parts[0] is not ("entries" or "media")) return false;
        return parts.All(p => p.Length > 0 && p != "." && p != ".." && p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }
}
