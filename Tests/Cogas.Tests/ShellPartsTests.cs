using Xunit;

namespace Cogas.Tests;

public class ShellPartsTests
{
    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Cogas.csproj")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Cogas.csproj not found above the test folder");
    }

    // A part that holds content must show it even when no chrome style has a
    // template for it: in a window without a chrome class, or under a style
    // that leaves the part alone.
    [Theory]
    [InlineData("SidebarFrame")]
    [InlineData("ContentFrame")]
    [InlineData("PageHeader")]
    [InlineData("PageFooter")]
    public void EveryContentPartHasATemplateThatNeedsNoChromeClass(string part)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "Views", "Shell", "ShellBase.axaml"));

        Assert.Contains($"<Style Selector=\"shell|{part}\">", text);
        var markup = System.Text.RegularExpressions.Regex.Replace(text, "<!--.*?-->", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.DoesNotContain("chrome-", markup);
    }

    [Fact]
    public void TheBaseTemplatesComeBeforeAnyChromeStyle()
    {
        var app = File.ReadAllText(Path.Combine(RepoRoot(), "App.axaml"));

        var baseAt = app.IndexOf("Views/Shell/ShellBase.axaml", StringComparison.Ordinal);
        var classicAt = app.IndexOf("Views/Shell/ClassicChrome.axaml", StringComparison.Ordinal);

        Assert.True(baseAt >= 0, "App.axaml does not include ShellBase.axaml");
        Assert.True(baseAt < classicAt, "ShellBase.axaml must be included before the chrome styles so they win");
    }
}
