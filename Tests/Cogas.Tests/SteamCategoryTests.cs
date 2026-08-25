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
}
