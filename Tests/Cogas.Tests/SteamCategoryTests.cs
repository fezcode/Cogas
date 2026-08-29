using Cogas.Providers;
using Xunit;

namespace Cogas.Tests;

public class SteamCategoryTests
{
    const string SharedConfig = """
        "UserRoamingConfigStore"
        {
            "Software"
            {
                "Valve"
                {
                    "Steam"
                    {
                        "Apps"
                        {
                            "620"
                            {
                                "tags"
                                {
                                    "0"    "Backlog"
                                    "1"    "Favorites"
                                }
                            }
                            "292030"
                            {
                                "tags"
                                {
                                    "0"    "Backlog"
                                }
                            }
                            "440"
                            {
                                "LastPlayed"    "1700000000"
                            }
                        }
                    }
                }
            }
        }
        """;

    [Fact]
    public void GroupsAppIdsByCategoryName()
    {
        var cats = SteamCategories.ParseSharedConfig(SharedConfig);

        Assert.Equal(new[] { "620", "292030" }, cats["Backlog"]);
        Assert.Equal(new[] { "620" }, cats["Favorites"]);
    }

    [Fact]
    public void AppsWithoutTagsAreIgnored()
    {
        var cats = SteamCategories.ParseSharedConfig(SharedConfig);
        Assert.DoesNotContain(cats.Values.SelectMany(v => v), id => id == "440");
    }

    [Fact]
    public void HandlesTheLocalConfigStoreRootToo()
    {
        // Steam writes one root name or the other depending on the file.
        var local = SharedConfig.Replace("UserRoamingConfigStore", "UserLocalConfigStore");
        Assert.Single(SteamCategories.ParseSharedConfig(local)["Favorites"]);
    }

    [Fact]
    public void CategoryNamesMatchCaseInsensitively()
    {
        var cats = SteamCategories.ParseSharedConfig(SharedConfig);
        Assert.True(cats.ContainsKey("backlog"));
    }

    [Fact]
    public void EmptyOrUnrelatedConfigGivesNothing()
    {
        Assert.Empty(SteamCategories.ParseSharedConfig("""
            "UserRoamingConfigStore"
            {
                "Software"
                {
                    "Valve" { "Steam" { } }
                }
            }
            """));
    }

    [Fact]
    public void BlankTagNamesAreSkipped()
    {
        const string vdf = """
            "UserRoamingConfigStore"
            {
                "Software" { "Valve" { "Steam" { "Apps" {
                    "620" { "tags" { "0" "" "1" "Real" } }
                } } } }
            }
            """;
        var cats = SteamCategories.ParseSharedConfig(vdf);

        Assert.Single(cats);
        Assert.True(cats.ContainsKey("Real"));
    }

    [Fact]
    public void SameAppIsNotListedTwiceInOneCategory()
    {
        const string vdf = """
            "UserRoamingConfigStore"
            {
                "Software" { "Valve" { "Steam" { "Apps" {
                    "620" { "tags" { "0" "Backlog" "1" "backlog" } }
                } } } }
            }
            """;
        Assert.Single(SteamCategories.ParseSharedConfig(vdf)["Backlog"]);
    }

    // ---- the cloud-storage format the current library uses ----

    // Shaped like a real cloud-storage-namespace-1.json: [key, record] pairs, each
    // collection a JSON string inside its record, alongside unrelated keys.
    const string Cloud = """
        [
          ["showcases.0", {"key": "showcases.0", "timestamp": 1634682706, "value": "{\"nShowcaseId\":0}", "version": "673"}],
          ["user-collections.favorite", {"key": "user-collections.favorite", "timestamp": 1782764019,
            "value": "{\"id\":\"favorite\",\"name\":\"Favoriler\",\"added\":[214490,242920,620],\"removed\":[]}", "version": "2640"}],
          ["user-collections.hidden", {"key": "user-collections.hidden", "timestamp": 1703698870,
            "value": "{\"id\":\"hidden\",\"name\":\"Gizlenmiş\",\"added\":[999],\"removed\":[]}", "version": "895"}],
          ["user-collections.uc-abc", {"key": "user-collections.uc-abc", "timestamp": 1722285155,
            "value": "{\"id\":\"uc-abc\",\"name\":\"Backlog\",\"added\":[620,292030,440],\"removed\":[440]}", "version": "1579"}],
          ["user-collections.uc-gone", {"key": "user-collections.uc-gone", "timestamp": 1647134992, "is_deleted": true, "version": "673"}],
          ["user-collections.uc-dyn", {"key": "user-collections.uc-dyn", "timestamp": 1647134992,
            "value": "{\"id\":\"uc-dyn\",\"name\":\"Dynamic\",\"added\":[],\"removed\":[],\"filterSpec\":{\"nFormatVersion\":2}}", "version": "700"}],
          ["user-collections.uc-bad", {"key": "user-collections.uc-bad", "timestamp": 1647134992, "value": "not json", "version": "700"}]
        ]
        """;

    [Fact]
    public void CloudCollectionsGroupAppIdsByCollectionName()
    {
        var cats = SteamCategories.ParseCloudCollections(Cloud);

        Assert.Equal(new[] { "214490", "242920", "620" }, cats["Favoriler"]);
        Assert.Equal(new[] { "620", "292030" }, cats["Backlog"]);
    }

    [Fact]
    public void CloudHonoursThePendingRemovals()
    {
        // 440 is in "added" but also in "removed": it was taken out elsewhere.
        Assert.DoesNotContain("440", SteamCategories.ParseCloudCollections(Cloud)["Backlog"]);
    }

    [Fact]
    public void CloudSkipsHiddenDeletedEmptyAndBrokenRecords()
    {
        var cats = SteamCategories.ParseCloudCollections(Cloud);

        Assert.Equal(2, cats.Count);
        Assert.False(cats.ContainsKey("Gizlenmiş"));
        Assert.False(cats.ContainsKey("Dynamic"));
    }

    [Fact]
    public void CloudGivesNothingForUnrelatedOrMalformedInput()
    {
        Assert.Empty(SteamCategories.ParseCloudCollections("[]"));
        Assert.Empty(SteamCategories.ParseCloudCollections("{}"));
        Assert.Empty(SteamCategories.ParseCloudCollections("""[["showcases.0", {"value": "{}"}]]"""));
    }

    [Fact]
    public void ParsePicksTheFormatByFileName()
    {
        Assert.True(SteamCategories.Parse(@"C:\steam\userdata\1\config\cloudstorage\cloud-storage-namespace-1.json", Cloud)
            .ContainsKey("Favoriler"));
        Assert.True(SteamCategories.Parse(@"C:\steam\userdata\1\7\remote\sharedconfig.vdf", SharedConfig)
            .ContainsKey("Favorites"));
    }

    [Fact]
    public void CollectionFilesFindsBothGenerationsAndSkipsModifiedStubs()
    {
        var root = Path.Combine(Path.GetTempPath(), "cogas-steamcats-" + Guid.NewGuid().ToString("N"));
        try
        {
            var account = Path.Combine(root, "userdata", "194450631");
            Directory.CreateDirectory(Path.Combine(account, "7", "remote"));
            Directory.CreateDirectory(Path.Combine(account, "config", "cloudstorage"));
            File.WriteAllText(Path.Combine(account, "7", "remote", "sharedconfig.vdf"), "");
            File.WriteAllText(Path.Combine(account, "config", "cloudstorage", "cloud-storage-namespace-1.json"), "[]");
            File.WriteAllText(Path.Combine(account, "config", "cloudstorage", "cloud-storage-namespace-1.modified.json"), "[]");
            File.WriteAllText(Path.Combine(account, "config", "cloudstorage", "cloud-storage-namespaces.json"), "[]");

            var files = SteamCategories.CollectionFiles(root).Select(Path.GetFileName).OrderBy(f => f).ToList();

            Assert.Equal(new[] { "cloud-storage-namespace-1.json", "sharedconfig.vdf" }, files);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
