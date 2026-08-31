using System.Text.Encodings.Web;
using System.Text.Json;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

/// <summary>
/// The menu tree goes on the wire in the shape docs/hoswl-protocol.md specifies, so
/// the serialization is worth pinning: Hisashi drops a client whose line it cannot
/// read, and there is no error to see from here when it does.
/// </summary>
public class HoswlNodeTests
{
    // Mirrors HoswlClient's own options; the point of these tests is the bytes that
    // reach the pipe, so they have to be encoded the same way.
    static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    static string Json(object value) => JsonSerializer.Serialize(value, Options);

    [Fact]
    public void APlainItemCarriesOnlyIdAndLabel()
    {
        // Absent is not the same as false: "enabled":false greys the row out.
        Assert.Equal("""{"id":"file.new","label":"New"}""", Json(HoswlNode.Item("file.new", "New")));
    }

    [Fact]
    public void AShortcutHintIsCarriedThrough()
    {
        Assert.Equal("""{"id":"file.new","label":"New","key":"Ctrl+N"}""",
            Json(HoswlNode.Item("file.new", "New", "Ctrl+N")));
    }

    [Fact]
    public void DisabledAndCheckedStatesSerialize()
    {
        Assert.Equal("""{"id":"view.old","label":"Legacy","enabled":false}""",
            Json(HoswlNode.Item("view.old", "Legacy", enabled: false)));
        Assert.Equal("""{"id":"view.wrap","label":"Wrap","check":true}""",
            Json(HoswlNode.Item("view.wrap", "Wrap", check: true)));
        Assert.Equal("""{"id":"view.wrap","label":"Wrap","check":false}""",
            Json(HoswlNode.Item("view.wrap", "Wrap", check: false)));
    }

    [Fact]
    public void ASeparatorIsNothingButItsFlag()
    {
        Assert.Equal("""{"sep":true}""", Json(HoswlNode.Separator()));
    }

    [Fact]
    public void AMenuNestsItsItems()
    {
        var menu = HoswlNode.Menu("file", "File",
            HoswlNode.Item("file.new", "New"),
            HoswlNode.Separator(),
            HoswlNode.Item("file.quit", "Quit", "Ctrl+Q"));

        Assert.Equal(
            """{"id":"file","label":"File","items":[{"id":"file.new","label":"New"},{"sep":true},""" +
            """{"id":"file.quit","label":"Quit","key":"Ctrl+Q"}]}""",
            Json(menu));
    }

    [Fact]
    public void TheWholeTreeIsOneLineWithNoNewlines()
    {
        // Framing is one JSON object per line; an embedded newline would split the
        // message in two and get the client dropped.
        var line = Json(new
        {
            t = "menu",
            menus = new[] { HoswlNode.Menu("file", "File", HoswlNode.Item("file.new", "New")) },
        });

        Assert.DoesNotContain('\n', line);
        Assert.StartsWith("""{"t":"menu","menus":[""", line);
    }
}
