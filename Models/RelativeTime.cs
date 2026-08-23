namespace Cogas.Models;

/// <summary>Turns a timestamp into the phrasing a status line wants: "4 minutes ago".</summary>
public static class RelativeTime
{
    public static string Describe(DateTime? utc, string neverText = "never")
    {
        if (utc == null) return neverText;

        var delta = DateTime.UtcNow - utc.Value;
        if (delta < TimeSpan.Zero) delta = TimeSpan.Zero;

        return delta switch
        {
            { TotalSeconds: < 45 } => "just now",
            { TotalMinutes: < 2 } => "a minute ago",
            { TotalMinutes: < 60 } => $"{(int)delta.TotalMinutes} minutes ago",
            { TotalHours: < 2 } => "an hour ago",
            { TotalHours: < 24 } => $"{(int)delta.TotalHours} hours ago",
            { TotalDays: < 2 } => "yesterday",
            { TotalDays: < 30 } => $"{(int)delta.TotalDays} days ago",
            { TotalDays: < 60 } => "last month",
            { TotalDays: < 365 } => $"{(int)(delta.TotalDays / 30)} months ago",
            _ => "over a year ago",
        };
    }

    /// <summary>Relative phrasing plus the exact local timestamp, for tooltips.</summary>
    public static string DescribeWithExact(DateTime? utc, string neverText = "never")
    {
        if (utc == null) return neverText;
        return $"{Describe(utc)} ({utc.Value.ToLocalTime():d MMM yyyy HH:mm})";
    }
}
