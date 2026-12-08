using Cogas.Providers;
using Cogas.Services.Guides;

namespace Cogas.Services;

/// <summary>Composition root: builds and wires every service once at startup.</summary>
public sealed class AppServices
{
    public Db Db { get; }
    public SettingsService Settings { get; }
    public CoverCache Covers { get; }
    public HeroArtService HeroArt { get; }
    public GameSizeService Sizes { get; }
    public LibraryService Library { get; }
    public SteamWebApi Steam { get; }
    public SteamStore SteamStore { get; }
    public ItadClient Itad { get; }
    public GogApi Gog { get; }
    public EpicApi Epic { get; }
    public ReviewService Reviews { get; }
    public MsStoreCatalog MsStore { get; }
    public CoverArtService CoverArt { get; }
    public CollectionService Collections { get; }
    public AchievementService Achievements { get; }
    public PlayHistoryService PlayHistory { get; }
    public SessionTracker Sessions { get; }
    public LaunchOptionsService LaunchOptions { get; }
    public RunningGame Running { get; }
    public WikidataClient Wikidata { get; }
    /// <summary>Replaceable so a test can stand in for Wikidata.</summary>
    public GameIdService GameIds { get; set; }

    /// <summary>Who is signed in to the guides site; replaced when a run names another site.</summary>
    public Guides.GuideAccount GuideAccount { get; set; }
    public IReadOnlyList<IGameProvider> Providers { get; }

    /// <summary>Folder holding the SQLite database and the cover-art cache.</summary>
    public string DataDir { get; }

    public string CoverDir { get; }

    /// <param name="dataDir">An isolated data folder, or null for the user's normal library.</param>
    public AppServices(string? dataDir = null)
    {
        // %APPDATA%\fezcode\cogas
        DataDir = dataDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fezcode", "cogas");
        Directory.CreateDirectory(DataDir);
        CoverDir = Path.Combine(DataDir, "covers");

        if (dataDir == null) MigrateLegacyData(DataDir);

        Db = StartupTrace.Time("  new Db (open + schema)", () => new Db(Path.Combine(DataDir, "cogas.db")));
        Settings = new SettingsService(Db);
        Covers = new CoverCache(CoverDir, Db.CoverImageGet);
        Wikidata = new WikidataClient();
        Reviews = new ReviewService(Db, Settings, new WikidataScores(Wikidata));
        GameIds = new GameIdService(Db, Wikidata);
        // A data directory of its own means a test or a tool, and those never reach the real site
        // by themselves: they put a site of their own here when they want one.
        GuideAccount = new Guides.GuideAccount(Settings, new Guides.GuideSite(
            new Uri(Guides.GuideSite.DefaultAddress + "/"), dataDir != null ? new Guides.NoSite() : null));
        MsStore = new MsStoreCatalog(Db, Settings);
        CoverArt = new CoverArtService(Db, DataDir);
        try { CoverArt.MigrateLegacyFiles(); }
        catch { /* a cover that will not move is not worth failing startup over */ }
        SteamStore = new SteamStore(Db, Settings);
        Collections = new CollectionService(Db);
        PlayHistory = new PlayHistoryService(Db);
        Sessions = new SessionTracker(Db);
        LaunchOptions = new LaunchOptionsService(Db);
        Running = new RunningGame(Sessions);

        var reg = new WindowsRegistryReader();
        var steam = Steam = new SteamWebApi();
        Achievements = new AchievementService(Db, Settings, steam);
        Gog = new GogApi();
        Epic = new EpicApi();

        Providers = new IGameProvider[]
        {
            new SteamProvider(reg),
            new EpicProvider(),
            new GogProvider(reg),
            new UbisoftProvider(reg),
            new BattleNetProvider(reg),
            new EaProvider(reg),
            new WindowsStoreProvider(reg, MsStore),
            new CustomProvider(Db),
        };

        HeroArt = new HeroArtService(Providers, MsStore);
        Sizes = new GameSizeService(Db);
        Library = new LibraryService(Providers, Db, Settings, steam, Gog, Epic);
        Itad = new ItadClient(Settings);
    }

    /// <summary>
    /// Releases before 0.3.0 kept everything in %LocalAppData%\Cogas. Move that
    /// content across once so an upgrade keeps its library, wishlist and keys.
    /// Runs before the database is opened, and never overwrites newer data.
    /// </summary>
    static void MigrateLegacyData(string dataDir)
    {
        try
        {
            var legacy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cogas");
            if (!Directory.Exists(legacy)) return;
            if (File.Exists(Path.Combine(dataDir, "cogas.db"))) return; // already migrated

            foreach (var file in Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(dataDir, Path.GetRelativePath(legacy, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target)) continue;
                File.Move(file, target);
            }

            // Leave the old folder behind if anything could not be moved.
            if (!Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories).Any())
                Directory.Delete(legacy, recursive: true);
        }
        catch
        {
            // A failed migration must never stop the app from starting; the worst
            // case is an empty library the user can rescan.
        }
    }
}
