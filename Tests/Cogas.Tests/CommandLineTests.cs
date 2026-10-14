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
}
