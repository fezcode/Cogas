using System.Text.RegularExpressions;

namespace Cogas.Models.Guides;

/// <summary>
/// One id per game, the same whatever store it came from: <c>wd:Q…</c> from Wikidata,
/// or <c>local:&lt;uuid&gt;</c> until a match is found.
/// </summary>
public sealed partial record GameId
{
    public string Value { get; }

    GameId(string value) => Value = value;

    public bool IsLocal => Value.StartsWith("local:", StringComparison.Ordinal);

    /// <summary>The part used in a game folder's name.</summary>
    public string Tail => IsLocal ? "local-" + Value[6..14] : Value[3..];

    public string? WikidataUrl => IsLocal ? null : "https://www.wikidata.org/wiki/" + Value[3..];

    public static GameId NewLocal() => new("local:" + Guid.NewGuid().ToString("D"));

    public static GameId Wikidata(string q) => Parse("wd:" + q) ?? throw new ArgumentException("Not a Wikidata item id: " + q);

    public static GameId? Parse(string? raw)
    {
        if (raw == null) return null;
        if (Wd().IsMatch(raw)) return new GameId(raw);
        if (raw.StartsWith("local:", StringComparison.Ordinal) &&
            Guid.TryParseExact(raw[6..], "D", out var g))
            return new GameId("local:" + g.ToString("D"));
        return null;
    }

    /// <summary>What a person pastes into "Wrong game?": an item id or its Wikidata address.</summary>
    public static GameId? FromUserInput(string? input)
    {
        var m = Pasted().Match((input ?? "").Trim());
        return m.Success ? Parse("wd:Q" + m.Groups[1].Value) : null;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^wd:Q[1-9][0-9]*$")]
    private static partial Regex Wd();

    [GeneratedRegex(@"^(?:wd:|https?://(?:www\.)?wikidata\.org/(?:wiki|entity)/)?[Qq]([1-9][0-9]*)(?:[#?].*)?$")]
    private static partial Regex Pasted();
}
