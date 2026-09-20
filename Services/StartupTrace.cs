using System.Diagnostics;
using System.Text;

namespace Cogas.Services;

/// <summary>
/// Millisecond timings for the launch path, written to
/// %APPDATA%\fezcode\cogas\startup-trace.log when COGAS_STARTUP_TRACE is set.
/// Off by default and near-free when off: one static bool test per mark.
/// </summary>
public static class StartupTrace
{
    static readonly bool Enabled =
        Environment.GetEnvironmentVariable("COGAS_STARTUP_TRACE") is { Length: > 0 };

    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly StringBuilder Log = new();
    static readonly object Gate = new();
    static double _last;

    /// <summary>Records how long since the previous mark, and since process start.</summary>
    public static void Mark(string label)
    {
        if (!Enabled) return;
        lock (Gate)
        {
            var now = Clock.Elapsed.TotalMilliseconds;
            Log.AppendLine(
                $"{now,9:F1} ms  (+{now - _last,7:F1})  [{Environment.CurrentManagedThreadId,3}]  {label}");
            _last = now;
        }
    }

    /// <summary>Times one block and marks it. Returns whatever the block returns.</summary>
    public static T Time<T>(string label, Func<T> work)
    {
        if (!Enabled) return work();
        var start = Clock.Elapsed.TotalMilliseconds;
        var result = work();
        var end = Clock.Elapsed.TotalMilliseconds;
        lock (Gate)
        {
            Log.AppendLine(
                $"{end,9:F1} ms  ({end - start,8:F1})  [{Environment.CurrentManagedThreadId,3}]  {label}");
            _last = end;
        }
        return result;
    }

    public static void Time(string label, Action work) => Time(label, () => { work(); return 0; });

    /// <summary>Flushes everything collected so far to disk.</summary>
    public static void Flush(string dataDir)
    {
        if (!Enabled) return;
        try
        {
            lock (Gate)
                File.WriteAllText(Path.Combine(dataDir, "startup-trace.log"), Log.ToString());
        }
        catch
        {
            // A trace that cannot be written is not worth failing a launch over.
        }
    }
}
