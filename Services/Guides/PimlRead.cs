using System.Globalization;
using Piml;

namespace Cogas.Services.Guides;

/// <summary>Reads guide files leniently: a missing or oddly typed key is absent, never a crash.</summary>
sealed class PimlRead
{
    readonly IReadOnlyList<string> _lines;

    public PimlRead(PimlDocument doc)
    {
        Root = doc.Root;
        _lines = doc.Lines;
    }

    public PimlObject Root { get; }

    public string? Str(PimlObject? o, string key)
    {
        if (o == null || !o.TryGetValue(key, out var node)) return null;
        return Text(node, key);
    }

    public string? Text(PimlNode node, string? key = null) => node switch
    {
        PimlString s => s.Value,
        PimlInteger i => i.Value.ToString(CultureInfo.InvariantCulture),
        PimlBoolean b => b.Value ? "true" : "false",
        PimlFloat f => RawFloat(key, f.Value) ?? f.Value.ToString("R", CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>
    /// PIML reads an unquoted 1.38290 as a number, which would drop the trailing zero
    /// of what is really a version string. The original spelling is still in the text.
    /// </summary>
    string? RawFloat(string? key, double value)
    {
        if (key == null) return null;
        var head = "(" + key + ") ";
        foreach (var line in _lines)
        {
            var t = line.TrimStart();
            if (!t.StartsWith(head, StringComparison.Ordinal)) continue;
            var raw = t[head.Length..];
            var hash = raw.IndexOf(" #", StringComparison.Ordinal);
            if (hash >= 0) raw = raw[..hash];
            raw = raw.Trim();
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v.Equals(value))
                return raw;
        }
        return null;
    }

    public static long? Int(PimlObject? o, string key) =>
        o != null && o.TryGetValue(key, out var node)
            ? node switch
            {
                PimlInteger i => i.Value,
                PimlString s when long.TryParse(s.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) => v,
                _ => null,
            }
            : null;

    public static bool Bool(PimlObject? o, string key) =>
        o != null && o.TryGetValue(key, out var node) &&
        (node is PimlBoolean { Value: true } || node is PimlString { Value: "true" });

    public static PimlObject? Obj(PimlObject? o, string key) =>
        o != null && o.TryGetValue(key, out var node) ? node as PimlObject : null;

    public static IEnumerable<PimlNode> Items(PimlObject? o, string key) =>
        o != null && o.TryGetValue(key, out var node) && node is PimlArray a ? a : Enumerable.Empty<PimlNode>();

    public static DateTime Date(string? raw) =>
        DateTime.TryParse(raw, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var v)
            ? v
            : DateTime.MinValue;

    public static string Date(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static PimlNode Clone(PimlNode node)
    {
        switch (node)
        {
            case PimlObject o:
                var copy = new PimlObject();
                foreach (var key in o.Keys) copy.Add(key, Clone(o[key]));
                return copy;
            case PimlArray a:
                var list = new PimlArray();
                foreach (var item in a) list.Add(Clone(item));
                return list;
            default:
                return node;
        }
    }
}
