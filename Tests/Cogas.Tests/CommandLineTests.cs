using Xunit;

namespace Cogas.Tests;

public class CommandLineTests
{
    [Fact]
    public void NoArgumentsIsAPlainLaunch()
    {
        var options = CommandLine.Parse(Array.Empty<string>());

        Assert.False(options.BigPicture);
        Assert.False(options.Help);
        Assert.False(options.Version);
        Assert.Empty(options.Unknown);
    }

    [Fact]
    public void NullArgumentsIsAPlainLaunch()
    {
        var options = CommandLine.Parse(null);

        Assert.False(options.BigPicture || options.Help || options.Version);
        Assert.Empty(options.Unknown);
    }

    [Theory]
    [InlineData("--big-picture")]
    [InlineData("--BIG-PICTURE")]
    [InlineData("--bigpicture")]
    [InlineData("/big-picture")]
    public void BigPictureFlagIsRecognised(string arg)
    {
        var options = CommandLine.Parse(new[] { arg });

        Assert.True(options.BigPicture);
        Assert.Empty(options.Unknown);
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    [InlineData("/?")]
    public void HelpFlagIsRecognised(string arg) =>
        Assert.True(CommandLine.Parse(new[] { arg }).Help);

    [Theory]
    [InlineData("-v")]
    [InlineData("--version")]
    public void VersionFlagIsRecognised(string arg) =>
        Assert.True(CommandLine.Parse(new[] { arg }).Version);

    [Fact]
    public void UnknownArgumentsAreKeptButDoNotStopBigPicture()
    {
        var options = CommandLine.Parse(new[] { "--whatever", "--big-picture", "" });

        Assert.True(options.BigPicture);
        Assert.Equal(new[] { "--whatever" }, options.Unknown);
    }

    [Fact]
    public void HelpTextDocumentsEveryFlag()
    {
        var help = CommandLine.HelpText("1.2.3");

        Assert.Contains("Cogas 1.2.3", help);
        Assert.Contains("--big-picture", help);
        Assert.Contains("--help", help);
        Assert.Contains("--version", help);
    }

    [Fact]
    public void ThemeAndPageAreParsed()
    {
        var o = CommandLine.Parse(new[] { "--theme", "blueprint", "--page", "settings" });

        Assert.Equal("blueprint", o.Theme);
        Assert.Equal("settings", o.Page);
        Assert.Empty(o.Unknown);
    }

    [Fact]
    public void AGuidesVaultForThisRunIsParsed()
    {
        var o = CommandLine.Parse(new[] { "--guides-vault", "D:/Some Folder/CogasGuidesVault" });

        Assert.Equal("D:/Some Folder/CogasGuidesVault", o.GuidesVault);
        Assert.Empty(o.Unknown);
    }

    [Fact]
    public void AGuidesSiteForThisRunIsParsed()
    {
        var o = CommandLine.Parse(new[] { "--guides-site", "http://127.0.0.1:8799" });

        Assert.Equal("http://127.0.0.1:8799", o.GuidesSite);
        Assert.Empty(o.Unknown);
        Assert.Contains("--guides-site", CommandLine.HelpText("1"));
    }

    [Fact]
    public void ThemeWithoutAValueIsIgnored()
    {
        var o = CommandLine.Parse(new[] { "--theme" });

        Assert.Null(o.Theme);
    }

    [Fact]
    public void AFlagIsNeverTakenAsAThemeValue()
    {
        var o = CommandLine.Parse(new[] { "--theme", "--big-picture" });

        Assert.Null(o.Theme);
        Assert.True(o.BigPicture);
    }
}
