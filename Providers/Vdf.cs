using System.Text;

namespace Cogas.Providers;

/// <summary>Minimal parser for Valve's KeyValues ("VDF"/ACF) text format.</summary>
public sealed class VdfNode
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? this[string key] => Values.TryGetValue(key, out var v) ? v : null;
    public VdfNode? Child(string key) => Children.TryGetValue(key, out var c) ? c : null;
}

public static class Vdf
{
    public static VdfNode Parse(string text)
    {
        var pos = 0;
        var root = new VdfNode();
        ParseBlock(text, ref pos, root, topLevel: true);
        return root;
    }

    static void ParseBlock(string s, ref int pos, VdfNode node, bool topLevel = false)
    {
        while (true)
        {
            SkipWs(s, ref pos);
            if (pos >= s.Length)
            {
                if (topLevel) return;
                throw new FormatException("Unexpected end of VDF data.");
            }
            if (s[pos] == '}') { pos++; return; }

            var key = ReadToken(s, ref pos);
            SkipWs(s, ref pos);
            if (pos < s.Length && s[pos] == '{')
            {
                pos++;
                var child = new VdfNode();
                ParseBlock(s, ref pos, child);
                node.Children[key] = child;
            }
            else
            {
                node.Values[key] = ReadToken(s, ref pos);
            }
        }
    }

    static void SkipWs(string s, ref int pos)
    {
        while (pos < s.Length)
        {
            if (char.IsWhiteSpace(s[pos])) { pos++; continue; }
            if (s[pos] == '/' && pos + 1 < s.Length && s[pos + 1] == '/')
            {
                while (pos < s.Length && s[pos] != '\n') pos++;
                continue;
            }
            break;
        }
    }

    static string ReadToken(string s, ref int pos)
    {
        if (pos >= s.Length) throw new FormatException("Unexpected end of VDF data.");
        if (s[pos] == '"')
        {
            pos++;
            var sb = new StringBuilder();
            while (pos < s.Length && s[pos] != '"')
            {
                if (s[pos] == '\\' && pos + 1 < s.Length)
                {
                    pos++;
                    sb.Append(s[pos] switch { 'n' => '\n', 't' => '\t', var c => c });
                }
                else
                {
                    sb.Append(s[pos]);
                }
                pos++;
            }
            pos++; // closing quote
            return sb.ToString();
        }

        var start = pos;
        while (pos < s.Length && !char.IsWhiteSpace(s[pos]) && s[pos] != '{' && s[pos] != '}') pos++;
        return s[start..pos];
    }
}
