namespace Cogas.Models;

/// <summary>
/// A reference to an image kept inside the database rather than on disk:
/// <c>cogas-cover://42</c> names row 42 of <c>cover_images</c>.
///
/// A cover field holds one of three things — an http(s) URL from a store, a bare
/// file path, or one of these — and <see cref="Services.CoverCache"/> resolves all
/// three, so nothing downstream needs to know where an image lives.
/// </summary>
public static class CoverRef
{
    public const string Scheme = "cogas-cover://";

    public static string Make(long imageId) => Scheme + imageId;

    public static bool Is(string? value) =>
        value != null && value.StartsWith(Scheme, StringComparison.Ordinal);

    public static bool TryParse(string? value, out long imageId)
    {
        imageId = 0;
        return Is(value)
               && long.TryParse(value.AsSpan(Scheme.Length), out imageId)
               && imageId > 0;
    }
}
