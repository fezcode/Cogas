using Cogas.Providers;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class WindowsStoreTests
{
    [Theory]
    [InlineData("39C668CD.LaraCroftGO_3.0.90.671_x86__r7bfsmp40f67j", "39C668CD.LaraCroftGO_r7bfsmp40f67j")]
    [InlineData("Microsoft.MinecraftJavaEdition_1.0.5.0_x64__8wekyb3d8bbwe", "Microsoft.MinecraftJavaEdition_8wekyb3d8bbwe")]
    [InlineData("VideoLAN.VLC_3.2.1.0_x64__paz6r1rewnh0a", "VideoLAN.VLC_paz6r1rewnh0a")]
    [InlineData("24232AlperOzcetin.Tureng_1.2.0.13_neutral__9n2ce2f97t3e6", "24232AlperOzcetin.Tureng_9n2ce2f97t3e6")]
    public void DerivesFamilyNameFromFullName(string fullName, string expected) =>
        Assert.Equal(expected, WindowsStoreProvider.ToFamilyName(fullName));

    [Fact]
    public void RejectsMalformedPackageName() =>
        Assert.Null(WindowsStoreProvider.ToFamilyName("NotAPackageName"));

    [Fact]
    public void ReadsActivationIdFromManifest()
    {
        // Lara Croft GO uses "App"; the Xbox app does not, which is why it is read
        // rather than assumed.
        Assert.Equal("App", WindowsStoreProvider.ParseAppId(
            """<Applications><Application Id="App" Executable="Lara Croft GO.exe" /></Applications>"""));
        Assert.Equal("Microsoft.XboxApp", WindowsStoreProvider.ParseAppId(
            """<Applications><Application Id="Microsoft.XboxApp" Executable="x.exe" /></Applications>"""));
        Assert.Null(WindowsStoreProvider.ParseAppId("<Package />"));
    }

    [Fact]
    public void CatalogClassifiesGameVersusApplication()
    {
        const string game = """
            {"Products":[{"ProductId":"9NBLGGH3DT1K","ProductType":"Game","LocalizedProperties":[
              {"ProductTitle":"Lara Croft GO","Images":[
                {"ImagePurpose":"Poster","Width":720,"Height":1080,"Uri":"//img/poster"},
                {"ImagePurpose":"Logo","Width":300,"Height":300,"Uri":"//img/logo"}]}]}]}
            """;
        var row = MsStoreCatalog.Parse("39C668CD.LaraCroftGO_r7bfsmp40f67j", game);
        Assert.NotNull(row);
        Assert.True(row!.IsGame);
        Assert.Equal("9NBLGGH3DT1K", row.ProductId);
        Assert.Equal("Lara Croft GO", row.Title);
        Assert.Equal("https://img/poster", row.CoverUrl);

        const string app = """
            {"Products":[{"ProductId":"9NBLGGH4VVNH","ProductType":"Application","LocalizedProperties":[
              {"ProductTitle":"VLC UWP","Images":[]}]}]}
            """;
        var appRow = MsStoreCatalog.Parse("VideoLAN.VLC_paz6r1rewnh0a", app);
        Assert.NotNull(appRow);
        Assert.False(appRow!.IsGame);
    }

    [Fact]
    public void CatalogHandlesEmptyResponse() =>
        Assert.Null(MsStoreCatalog.Parse("x_y", """{"Products":[]}"""));

    [Fact]
    public void CatalogPrefersTallArtOverWideArt()
    {
        const string json = """
            {"Products":[{"ProductId":"P","ProductType":"Game","LocalizedProperties":[
              {"ProductTitle":"G","Images":[
                {"ImagePurpose":"Hero","Width":2400,"Height":1200,"Uri":"//img/wide"},
                {"ImagePurpose":"Hero","Width":558,"Height":756,"Uri":"//img/tall"},
                {"ImagePurpose":"Screenshot","Width":720,"Height":1280,"Uri":"//img/shot"}]}]}]}
            """;
        Assert.Equal("https://img/tall", MsStoreCatalog.Parse("a_b", json)!.CoverUrl);
    }
}

public class WikidataScoreTests
{
    [Theory]
    [InlineData("93/100", 93)]
    [InlineData("9/10", 90)]
    [InlineData("4.5/5", 90)]
    [InlineData("88%", 88)]
    [InlineData("100%", 100)]
    public void ParsesScoreNotations(string raw, int expected) =>
        Assert.Equal(expected, WikidataScores.ParseOutOfHundred(raw));

    [Theory]
    [InlineData("Positive")]
    [InlineData("")]
    [InlineData("120%")]
    [InlineData("5/0")]
    public void RejectsUnusableScores(string raw) =>
        Assert.Null(WikidataScores.ParseOutOfHundred(raw));

    [Fact]
    public void PrefersMetacriticOverOpenCritic()
    {
        // P447 Q150248 is Metacritic, Q21039459 is OpenCritic.
        const string json = """
            {"claims":{"P444":[
              {"mainsnak":{"datavalue":{"value":"94/100"}},
               "qualifiers":{"P447":[{"datavalue":{"value":{"id":"Q21039459"}}}]}},
              {"mainsnak":{"datavalue":{"value":"93/100"}},
               "qualifiers":{"P447":[{"datavalue":{"value":{"id":"Q150248"}}}]}}]}}
            """;
        var score = WikidataScores.ParseScore(json, "Q59756366");
        Assert.NotNull(score);
        Assert.Equal(93, score!.Value);
        Assert.Equal("Metacritic", score.Source);
    }

    [Fact]
    public void FallsBackToOpenCriticWhenMetacriticAbsent()
    {
        const string json = """
            {"claims":{"P444":[
              {"mainsnak":{"datavalue":{"value":"92/100"}},
               "qualifiers":{"P447":[{"datavalue":{"value":{"id":"Q21039459"}}}]}}]}}
            """;
        var score = WikidataScores.ParseScore(json);
        Assert.Equal(92, score!.Value);
        Assert.Equal("OpenCritic", score.Source);
    }

    [Fact]
    public void IgnoresScoresFromOtherPublications()
    {
        // IMDb (Q37312) is not a game-critic aggregate.
        const string json = """
            {"claims":{"P444":[
              {"mainsnak":{"datavalue":{"value":"9/10"}},
               "qualifiers":{"P447":[{"datavalue":{"value":{"id":"Q37312"}}}]}}]}}
            """;
        Assert.Null(WikidataScores.ParseScore(json));
    }
}
