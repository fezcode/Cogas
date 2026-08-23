using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Cogas.Models;

namespace Cogas.Providers;

/// <summary>
/// Scans installed Windows Store &amp; Xbox Game Pass games from XboxGames directories,
/// AppModel registry packages, and Windows Uninstall registries.
/// </summary>
public sealed class WindowsStoreProvider : IGameProvider
{
    readonly IRegistryReader _reg;

    public WindowsStoreProvider(IRegistryReader reg) => _reg = reg;

    public GameSource Source => GameSource.WindowsStore;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();

        // 1. Scan XboxGames directories across all logical drives
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady) continue;
                var xboxDir = Path.Combine(drive.RootDirectory.FullName, "XboxGames");
                if (!Directory.Exists(xboxDir)) continue;

                foreach (var gameFolder in Directory.EnumerateDirectories(xboxDir))
                {
                    ct.ThrowIfCancellationRequested();
                    var entry = TryScanXboxFolder(gameFolder);
                    if (entry != null)
                    {
                        result.Add(entry);
                    }
                }
            }
        }
        catch { /* ignore drive enumeration errors */ }

        // 2. Scan AppModel Packages in Registry
        try
        {
            var appModelRoot = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            foreach (var pkg in _reg.SubKeys(appModelRoot))
            {
                ct.ThrowIfCancellationRequested();
                var key = $@"{appModelRoot}\{pkg}";
                var displayName = _reg.GetString(key, "DisplayName");
                var packageRoot = _reg.GetString(key, "PackageRootFolder");

                if (string.IsNullOrWhiteSpace(displayName) || displayName.StartsWith("@{")) continue;
                if (IsIgnoredSystemOrApp(pkg) || IsIgnoredSystemOrApp(displayName)) continue;

                if (!string.IsNullOrEmpty(packageRoot) &&
                    (packageRoot.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                     packageRoot.Contains("XboxGames", StringComparison.OrdinalIgnoreCase)))
                {
                    if (HasGameCharacteristics(packageRoot, displayName))
                    {
                        var pfn = ExtractPackageFamilyName(pkg) ?? pkg;
                        result.Add(new GameEntry
                        {
                            Source = GameSource.WindowsStore,
                            SourceId = pfn,
                            Title = displayName,
                            Installed = true,
                            InstallDir = packageRoot,
                            LaunchUri = $"shell:AppsFolder\\{pfn}!App",
                        });
                    }
                }
            }
        }
        catch { /* ignore registry errors */ }

        // 3. Scan Uninstall Keys for WindowsStore entries
        try
        {
            var roots = new[]
            {
                @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };

            foreach (var root in roots)
            {
                foreach (var sub in _reg.SubKeys(root))
                {
                    ct.ThrowIfCancellationRequested();
                    var key = $@"{root}\{sub}";
                    var name = _reg.GetString(key, "DisplayName");
                    var installLoc = _reg.GetString(key, "InstallLocation");
                    var isStore = _reg.GetString(key, "WindowsStore") == "1";

                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (IsIgnoredSystemOrApp(name) || IsIgnoredSystemOrApp(sub)) continue;

                    if (isStore || (!string.IsNullOrEmpty(installLoc) &&
                        (installLoc.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                         installLoc.Contains("XboxGames", StringComparison.OrdinalIgnoreCase))))
                    {
                        if (HasGameCharacteristics(installLoc, name))
                        {
                            result.Add(new GameEntry
                            {
                                Source = GameSource.WindowsStore,
                                SourceId = sub,
                                Title = name,
                                Installed = true,
                                InstallDir = installLoc,
                                LaunchUri = !string.IsNullOrEmpty(installLoc) ? installLoc : $"shell:AppsFolder\\{sub}!App"
                            });
                        }
                    }
                }
            }
        }
        catch { /* ignore uninstall errors */ }

        return result
            .GroupBy(e => TitleNormalizer.Normalize(e.Title))
            .Select(g => g.First())
            .ToList();
    }, ct);

    static GameEntry? TryScanXboxFolder(string folderPath)
    {
        try
        {
            var folderName = Path.GetFileName(folderPath);
            if (string.IsNullOrWhiteSpace(folderName)) return null;

            // Blacklist Xbox system and save directories
            string[] ignoredXboxFolders =
            {
                "GameSave", ".GamingRoot", "GamingRoot", "DeliveryOptimization",
                "MSIXVC", "Deleted", "Temp", "Cache", "wgs", "pgs", ".wsus"
            };
            if (ignoredXboxFolders.Any(f => string.Equals(f, folderName, StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            var contentDir = Path.Combine(folderPath, "Content");
            var targetDir = Directory.Exists(contentDir) ? contentDir : folderPath;

            var configFile = Path.Combine(targetDir, "MicrosoftGame.config");
            if (!File.Exists(configFile))
            {
                configFile = Path.Combine(folderPath, "MicrosoftGame.config");
            }

            var manifestFile = Path.Combine(targetDir, "AppxManifest.xml");
            if (!File.Exists(manifestFile))
            {
                manifestFile = Path.Combine(folderPath, "AppxManifest.xml");
            }

            var launchHelper = Path.Combine(targetDir, "gamelaunchhelper.exe");
            if (!File.Exists(launchHelper))
            {
                launchHelper = Path.Combine(folderPath, "gamelaunchhelper.exe");
            }

            // Must have at least one genuine Xbox game configuration/helper file or valid game executable
            bool hasValidConfig = File.Exists(configFile) || File.Exists(manifestFile) || File.Exists(launchHelper);

            var firstExe = Directory.EnumerateFiles(targetDir, "*.exe")
                .FirstOrDefault(f => !Path.GetFileName(f).StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase) &&
                                     !Path.GetFileName(f).StartsWith("unins", StringComparison.OrdinalIgnoreCase) &&
                                     !Path.GetFileName(f).StartsWith("CrashReport", StringComparison.OrdinalIgnoreCase));

            if (!hasValidConfig && firstExe == null)
            {
                return null;
            }

            var title = folderName;
            string? exePath = File.Exists(launchHelper) ? launchHelper : firstExe;

            if (File.Exists(configFile))
            {
                try
                {
                    var doc = XDocument.Load(configFile);
                    var shellEl = doc.Descendants("ShellVisualElements").FirstOrDefault();
                    var nameAttr = shellEl?.Attribute("DisplayName")?.Value;
                    if (!string.IsNullOrWhiteSpace(nameAttr) && !nameAttr.StartsWith("@{") && !nameAttr.StartsWith("ms-resource:"))
                    {
                        title = nameAttr;
                    }

                    var exeEl = doc.Descendants("Executable").FirstOrDefault();
                    var exeName = exeEl?.Attribute("Name")?.Value;
                    if (!string.IsNullOrWhiteSpace(exeName))
                    {
                        var candidate = Path.Combine(targetDir, exeName);
                        if (File.Exists(candidate)) exePath = candidate;
                    }
                }
                catch { }
            }

            if (IsIgnoredSystemOrApp(title)) return null;

            return new GameEntry
            {
                Source = GameSource.WindowsStore,
                SourceId = title,
                Title = title,
                Installed = true,
                InstallDir = targetDir,
                LaunchUri = exePath ?? targetDir,
            };
        }
        catch
        {
            return null;
        }
    }

    static bool IsIgnoredSystemOrApp(string name)
    {
        string[] ignored =
        {
            // Windows & System components
            "Microsoft.Windows.", "Microsoft.XboxApp", "Microsoft.XboxGamingOverlay",
            "Microsoft.XboxIdentityProvider", "Microsoft.XboxSpeechToTextOverlay",
            "Microsoft.GamingServices", "Microsoft.Paint", "Microsoft.WindowsCalculator",
            "Microsoft.WindowsCamera", "Microsoft.WindowsStore", "Microsoft.Zune",
            "Microsoft.ScreenSketch", "Microsoft.YourPhone", "Microsoft.GetHelp",
            "Microsoft.Getstarted", "Microsoft.People", "Microsoft.Bing", "Cortana",
            "Windows Package Manager", "Windows Subsystem", "Windows Terminal", "Ark View",
            "Realtek", "NVIDIA", "Intel", "AMD", "Logitech", "Razer", "Corsair", "Dell", "HP", "Lenovo", "Asus", "MSI",

            // Xbox save containers & system folders
            "GameSave", "GamingRoot", ".GamingRoot", "DeliveryOptimization", "MSIXVC",

            // Linux distributions & WSL
            "Debian", "Ubuntu", "Kali", "openSUSE", "SLES", "Fedora", "Alpine", "Arch", "WSL", "Linux", "Pengwin", "SUSE",

            // Dev tools, utilities & productivity
            "PowerShell", "Python", "Node.js", "Docker", "Git", "Visual Studio", "VS Code", "Rust", "Go", "Java", "JDK",
            "Office", "Word", "Excel", "PowerPoint", "OneNote", "OneDrive", "Outlook",
            "WhatsApp", "Telegram", "Spotify", "Netflix", "VLC", "Slack", "Discord", "Teams", "Zoom", "Notepad",
            "Viewer", "Reader", "Adobe", "Extension", "Runtime", "Framework", "Plugin", "Driver", "Codec", "HEVC", "AV1"
        };
        return ignored.Any(ign => name.Contains(ign, StringComparison.OrdinalIgnoreCase));
    }

    static bool HasGameCharacteristics(string? path, string name)
    {
        if (IsIgnoredSystemOrApp(name)) return false;
        if (string.IsNullOrEmpty(path) && string.IsNullOrEmpty(name)) return false;

        if (!string.IsNullOrEmpty(path))
        {
            if (path.Contains("XboxGames", StringComparison.OrdinalIgnoreCase)) return true;
            if (File.Exists(Path.Combine(path, "MicrosoftGame.config"))) return true;
            if (File.Exists(Path.Combine(path, "gamelaunchhelper.exe"))) return true;

            var manifestPath = Path.Combine(path, "AppxManifest.xml");
            if (File.Exists(manifestPath))
            {
                try
                {
                    var text = File.ReadAllText(manifestPath);
                    if (text.Contains("Category=\"game\"", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("<Category>game</Category>", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("<Category>games</Category>", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("windows.xbox", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("xbox.live", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("windows.gameMode", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("TargetDeviceFamily Name=\"Windows.Xbox\"", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch { }
            }
        }

        // Recognized major Xbox / PC game titles
        string[] gameTitles = {
            "Age of Empires", "Forza", "Halo", "Minecraft", "Sea of Thieves",
            "Starfield", "Flight Simulator", "Fallout", "Doom", "Psychonauts",
            "Gears of War", "Gears 5", "Gears Tactics", "State of Decay",
            "Senua", "Hellblade", "Avowed", "Fable", "Clockwork Revolution",
            "South of Midnight", "Everwild", "Outer Worlds", "Grounded",
            "Hi-Fi RUSH", "Pentiment", "Redfall", "Dishonored", "Wolfenstein",
            "Prey", "The Elder Scrolls", "Skyrim", "Oblivion", "Morrowind",
            "Quake", "Deathloop", "Ghostwire", "Palworld", "Lies of P",
            "Chivalry", "Expedition 33", "Red Alert", "Death's Door", "Death's Gambit"
        };
        return gameTitles.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    static string? ExtractPackageFamilyName(string packageFullName)
    {
        var match = Regex.Match(packageFullName, @"^([^_]+)_.+?_([^_]+)$");
        if (match.Success)
        {
            return $"{match.Groups[1].Value}_{match.Groups[2].Value}";
        }
        return null;
    }
}
