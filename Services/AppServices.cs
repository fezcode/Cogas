using Cogas.Providers;

namespace Cogas.Services;

/// <summary>Composition root: builds and wires every service once at startup.</summary>
public sealed class AppServices
{
    public Db Db { get; }
    public SettingsService Settings { get; }
    public CoverCache Covers { get; }
    public LibraryService Library { get; }
    public ItadClient Itad { get; }
    public GogApi Gog { get; }
    public EpicApi Epic { get; }
    public IReadOnlyList<IGameProvider> Providers { get; }

    public AppServices()
    {
        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cogas");
        Directory.CreateDirectory(dataDir);

        Db = new Db(Path.Combine(dataDir, "cogas.db"));
        Settings = new SettingsService(Db);
        Covers = new CoverCache(Path.Combine(dataDir, "covers"));

        var reg = new WindowsRegistryReader();
        var steam = new SteamWebApi();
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
            new CustomProvider(Db),
        };

        Library = new LibraryService(Providers, Db, Settings, steam, Gog, Epic);
        Itad = new ItadClient(Settings);
    }
}
