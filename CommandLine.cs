namespace Cogas;

/// <summary>What the command line asked Cogas to do.</summary>
/// <param name="BigPicture">Open straight into Big Picture once the library is ready.</param>
/// <param name="Help">Print usage and exit.</param>
/// <param name="Version">Print the version and exit.</param>
/// <param name="Unknown">Arguments Cogas does not recognise; they are ignored.</param>
public sealed record StartupOptions(bool BigPicture, bool Help, bool Version, IReadOnlyList<string> Unknown)
{
    /// <summary>Developer flag: wear this theme for this run only. Never saved.</summary>
    public string? Theme { get; init; }

    /// <summary>Developer flag: open on this page instead of Library.</summary>
    public string? Page { get; init; }

    /// <summary>Developer flag: read guides from this vault for this run only. Never saved.</summary>
    public string? GuidesVault { get; init; }

    /// <summary>Developer flag: publish to this site for this run only (a local one, say). Never saved.</summary>
    public string? GuidesSite { get; init; }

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
        string? theme = null, page = null, guidesVault = null, guidesSite = null;
        var unknown = new List<string>();

        var list = (args ?? Array.Empty<string>()).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var raw = list[i];
            var arg = raw.Trim();
            if (arg.Length == 0) continue;

            // A value is the next argument, unless that is itself a flag: then the
            // option was given without one and is ignored.
            string? TakeValue()
            {
                if (i + 1 >= list.Count) return null;
                var next = list[i + 1].Trim();
                if (next.Length == 0 || next.StartsWith('-') || next.StartsWith('/')) return null;
                i++;
                return next;
            }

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
                case "--theme":
                    theme = TakeValue(); break;
                case "--page":
                    page = TakeValue(); break;
                case "--guides-vault":
                    guidesVault = TakeValue(); break;
                case "--guides-site":
                    guidesSite = TakeValue(); break;
                default:
                    unknown.Add(raw); break;
            }
        }

        return new StartupOptions(bigPicture, help, version, unknown) { Theme = theme, Page = page, GuidesVault = guidesVault, GuidesSite = guidesSite };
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

        Developer
          --theme <key>   Wear a theme for this run only, without saving it
          --page <name>   Open on a page (library, guides, store, deals, ...)
          --guides-vault <folder>
                          Read guides from this vault for this run only
          --guides-site <address>
                          Publish guides to this site for this run only

        Keys
          F11             Open Big Picture from the library

        Data lives in %APPDATA%\fezcode\cogas.
        """;
}
