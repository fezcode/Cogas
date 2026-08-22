using System.Text;

namespace Cogas.Models;

/// <summary>
/// Reduces a game title to a comparison key so "The Witcher® 3: Wild Hunt" (Steam)
/// and "The Witcher 3: Wild Hunt" (GOG) merge into one library row.
/// </summary>
public static class TitleNormalizer
{
    public static string Normalize(string title)
    {
        var sb = new StringBuilder(title.Length);
        foreach (var ch in title.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (ch is ' ' or '-' or ':' or '_' or '.') sb.Append(' ');
            // everything else (™ ® © ' , …) is dropped entirely
        }
        var norm = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (norm.StartsWith("the ", StringComparison.Ordinal)) norm = norm[4..];
        return norm;
    }
}
