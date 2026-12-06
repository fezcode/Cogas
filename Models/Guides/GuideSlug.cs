using System.Text;
using System.Text.RegularExpressions;

namespace Cogas.Models.Guides;

/// <summary>Names derived from titles, as docs/guide-format.md section 1 defines them.</summary>
public static partial class GuideSlug
{
    public const int MaxLength = 48;

    public static string Of(string? text)
    {
        var sb = new StringBuilder();
        var pendingDash = false;
        foreach (var rune in (text ?? "").EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                var lower = Rune.ToLowerInvariant(rune).ToString();
                var separator = pendingDash && sb.Length > 0 ? 1 : 0;
                if (sb.Length + separator + lower.Length > MaxLength) break;
                if (separator == 1) sb.Append('-');
                sb.Append(lower);
                pendingDash = false;
            }
            else
            {
                pendingDash = true;
            }
        }
        return sb.Length == 0 ? "untitled" : sb.ToString();
    }

    public static string GameFolder(string title, GameId id) => $"{Of(title)}-{id.Tail}";

    public static string GuideFolder(string title, Guid id) => $"{Of(title)}-{id.ToString("N")[..8]}";

    public static string EntryFile(int ordinal, string title) => $"entries/{ordinal:00}-{Of(title)}.md";

    public static bool IsEntryId(string? id) => id != null && EntryId().IsMatch(id);

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}$")]
    private static partial Regex EntryId();
}
