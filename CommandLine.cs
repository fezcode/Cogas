namespace Cogas;

/// <summary>What the command line asked Cogas to do.</summary>
/// <param name="BigPicture">Open straight into Big Picture once the library is ready.</param>
/// <param name="Help">Print usage and exit.</param>
/// <param name="Version">Print the version and exit.</param>
/// <param name="Unknown">Arguments Cogas does not recognise; they are ignored.</param>
public sealed record StartupOptions(bool BigPicture, bool Help, bool Version, IReadOnlyList<string> Unknown)
{
    public static readonly StartupOptions Default = new(false, false, false, Array.Empty<string>());
}

/// <summary>
/// Parses Cogas's command line. Kept free of Avalonia so the rules can be tested
/// without a window, and so <c>--help</c> never has to start the UI.
/// </summary>
public static class CommandLine
{
    public static StartupOptions Parse(IEnumerable<string>? args)
    {
        bool bigPicture = false, help = false, version = false;
        var unknown = new List<string>();

        foreach (var raw in args ?? Array.Empty<string>())
        {
            var arg = raw.Trim();
            if (arg.Length == 0) continue;

            // Windows users and shortcut targets reach for /flag as often as --flag.
            var key = arg.StartsWith('/') ? "--" + arg[1..] : arg;
            switch (key.ToLowerInvariant())
            {
                case "--big-picture":
                case "--bigpicture":
                    bigPicture = true; break;
                case "-h":
                case "--help":
                case "-?":
                case "--?":
                    help = true; break;
                case "-v":
                case "--version":
                    version = true; break;
                default:
                    unknown.Add(raw); break;
            }
        }

        return new StartupOptions(bigPicture, help, version, unknown);
    }

    /// <summary>The usage text printed by <c>-h/--help</c>.</summary>
    public static string HelpText(string version) => $"""
        Cogas {version} - one library for every game store

        Usage: Cogas.exe [options]

          --big-picture   Open straight into Big Picture, the full-screen
                          console-style home screen, once the library is ready.
                          Closing Big Picture leaves the normal Cogas window.
          -v, --version   Print version and exit
          -h, --help      Show this help and exit

        Keys
          F11             Open Big Picture from the library

        Data lives in %APPDATA%\fezcode\cogas.
        """;
}
