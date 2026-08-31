namespace Cogas.Models;

/// <summary>
/// What the user asked for when starting one platform's copy of a game: extra
/// parameters, and optionally the executable those parameters go to.
///
/// The executable only matters for platforms whose launch route has nowhere to put
/// arguments — see <see cref="LaunchPlan.ArgsNeedExecutable"/>. Everywhere else it
/// stays null and the platform's own launcher keeps doing the work.
/// </summary>
public sealed record LaunchOptions(string? ExePath, string? Args)
{
    public static readonly LaunchOptions None = new(null, null);

    /// <summary>Blank and whitespace-only fields mean "unset", so they never store.</summary>
    public LaunchOptions Trimmed() => new(Blank(ExePath), Blank(Args));

    public bool IsEmpty => Blank(ExePath) == null && Blank(Args) == null;

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
