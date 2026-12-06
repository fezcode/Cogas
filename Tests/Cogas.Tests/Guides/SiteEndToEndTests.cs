using System.Net;
using System.Text.RegularExpressions;
using Cogas.Models;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using Cogas.ViewModels;
using Cogas.ViewModels.Guides;
using SkiaSharp;
using Xunit;

namespace Cogas.Tests.Guides;

/// <summary>
/// The whole publishing path against a real guides site running on this computer.
/// Does nothing unless COGAS_SITE_E2E names the site (http://127.0.0.1:8799) and
/// COGAS_SITE_E2E_COOKIE holds a signed-in browser session there ("name=value").
/// The site needs COGAS_WIKIDATA_FAKE=Q59756366:Hades.
/// </summary>
public class SiteEndToEndTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-e2e-" + Guid.NewGuid().ToString("N"));
    static string? Address => Environment.GetEnvironmentVariable("COGAS_SITE_E2E");
    static string? Cookie => Environment.GetEnvironmentVariable("COGAS_SITE_E2E_COOKIE");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch { }
    }

    static void Trash(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, true);
        else if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>What a person does in the browser: open the page signed in, press Allow or Deny, follow the page back.</summary>
    static Action<string> Browser(string decision) => url => _ = Task.Run(async () =>
    {
        using var client = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false });
        var site = new Uri(url).GetLeftPart(UriPartial.Authority);

        using var page = new HttpRequestMessage(HttpMethod.Get, url);
        page.Headers.Add("Cookie", Cookie);
        var html = await (await client.SendAsync(page)).Content.ReadAsStringAsync();
        var fields = Regex.Matches(html, "<input type=\"hidden\" name=\"([^\"]+)\" value=\"([^\"]*)\"")
            .ToDictionary(m => m.Groups[1].Value, m => WebUtility.HtmlDecode(m.Groups[2].Value));
        fields["decision"] = decision;

        using var consent = new HttpRequestMessage(HttpMethod.Post, site + "/oauth/authorize") { Content = new FormUrlEncodedContent(fields) };
        consent.Headers.Add("Cookie", Cookie);
        consent.Headers.Add("Origin", site);
        consent.Headers.Add("Sec-Fetch-Site", "same-origin");
        var answer = await client.SendAsync(consent);
        var body = await answer.Content.ReadAsStringAsync();
        var back = answer.Headers.Location?.ToString()
                   ?? WebUtility.HtmlDecode(Regex.Match(body, "http://127\\.0\\.0\\.1:\\d+/callback[^\"'<> ]*").Value);
        if (back.Length > 0) await client.GetAsync(back);
    });

    static byte[] Png()
    {
        using var bmp = new SKBitmap(new SKImageInfo(1920, 1080, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.DarkSlateBlue);
            using var paint = new SKPaint { Color = SKColors.Orange };
            canvas.DrawCircle(960, 540, 300, paint);
        }
        using var image = SKImage.FromBitmap(bmp);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public async Task SignInPublishReviseTakeDownAndFetchAgainstARealSite()
    {
        if (Address == null || Cookie == null) return;

        Directory.CreateDirectory(Path.Combine(_root, "data"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        var services = new AppServices(Path.Combine(_root, "data"));
        var site = new GuideSite(GuideSite.ParseAddress(Address)!);
        services.GuideAccount = new GuideAccount(services.Settings, site);

        // Declining on the site signs nobody in.
        var declined = await Assert.ThrowsAsync<SiteException>(() => services.GuideAccount.SignInAsync(Browser("deny"), CancellationToken.None));
        Assert.Equal("access_denied", declined.Code);

        var me = await services.GuideAccount.SignInAsync(Browser("allow"), CancellationToken.None);
        Assert.StartsWith("u_", me.Id);

        var vault = GuideVault.Create(Path.Combine(_root, "docs"), "tester", Trash);
        services.Settings.Set("guides_vault", vault.Root);
        var hades = vault.EnsureGame(GameId.Parse("wd:Q59756366")!, "Hades", new[] { new StoreListing("steam", "1145360", "Hades") });
        var guide = vault.CreateGuide(hades, "Getting through Elysium " + Guid.NewGuid().ToString("N")[..6], new PlayedOn("steam", "1145360", "Hades", "1.38290"));
        guide.Game = hades;
        guide.Summary = "Where I kept dying and what finally worked.";
        var picture = vault.AddMedia(guide, GuideImages.Process(Png(), GuideProfile.V1, GuideImageFormat.Webp), "The arena", "paste");
        var photo = vault.AddMedia(guide, GuideImages.Process(Png(), GuideProfile.V1, GuideImageFormat.Jpeg), "The arena again", "file");
        var corner = new GuideEntry { Id = "e2", Title = "The safe corner", Spoiler = true, Tags = { "boss", "Elysium" } };
        var bosses = new GuideEntry { Id = "e1", Title = "The twin bosses", Children = { corner } };
        guide.Entries.Clear();
        guide.Entries.Add(bosses);
        guide.Entries.Add(new GuideEntry { Id = "e3", Title = "A heading with no text" });
        vault.WriteEntry(guide, bosses, $"Both **at once**. See [the corner](guide:e2).\n\n![The arena]({picture.File})\n\n- one\n- two\n\n> A quote.\n\n```\nMinotaur  14000 hp\n```\n");
        vault.WriteEntry(guide, corner, $"## Positioning\n\nHug the pillar. An [index term](guide:@index \"Pillar\").\n\n![Again]({photo.File})\n");
        vault.SaveGuide(guide);

        var vm = new GuidesViewModel(services, () => Array.Empty<LibraryItem>(), Trash, a => a(), _ => { });
        vm.Go(new GuideLocation(guide.Id));
        vm.OpenPublishCommand.Execute().Subscribe(_ => { });
        Assert.Empty(vm.PublishProblems);

        await vm.PublishAsync();
        Assert.True(vm.IsPublished, vm.PublishMessage);
        Assert.Equal(1, (await site.GuideAsync(guide.Id))!.Revision);
        Assert.StartsWith(site.AddressText + "/g/", vm.SiteUrl);

        // The site serves what was sent: unpacked, the pictures and text are the files in the vault.
        var served = Path.Combine(_root, "served");
        GuidePackage.Unpack(await site.PackageAsync(guide.Id, 1), served);
        foreach (var name in new[] { picture.File, photo.File, vm.Guide!.Entries[0].File! })
            Assert.Equal(File.ReadAllBytes(Path.Combine(guide.Folder, name.Replace('/', Path.DirectorySeparatorChar))),
                File.ReadAllBytes(Path.Combine(served, name.Replace('/', Path.DirectorySeparatorChar))));

        // Publishing the same revision twice is not offered; an edit makes revision 2.
        Assert.False(vm.CanPublish);
        vm.EditCommand.Execute().Subscribe(_ => { });
        vm.EntryBody += "\nAdded for revision two.\n";
        vm.DoneCommand.Execute().Subscribe(_ => { });
        await vm.PublishAsync();
        Assert.Equal(2, vm.Guide!.Origin!.PublishedRevision);
        Assert.Equal(2, (await site.GuideAsync(guide.Id))!.Revision);

        await vm.UnpublishAsync();
        Assert.True(vm.IsUnpublished, vm.PublishMessage);
        Assert.Null(await site.GuideAsync(guide.Id));
        await vm.PublishAgainAsync();
        Assert.False(vm.IsUnpublished, vm.PublishMessage);
        Assert.NotNull(await site.GuideAsync(guide.Id));

        // This PC falls behind: it believes revision 1 is the latest and offers its own 2.
        var stale = vault.Scan().Guides.Single();
        stale.Origin = stale.Origin! with { PublishedRevision = 1 };
        vault.SaveGuide(stale, touch: false);
        vault.WriteEntry(stale, stale.Entries[0], "A local edit the site never saw.\n");
        vault.SaveGuide(stale);
        vm.Reload();
        await vm.PublishAsync();
        Assert.True(vm.HasNewerRevision, vm.PublishMessage);

        await vm.GetSiteRevisionAsync();
        Assert.False(vm.HasNewerRevision, vm.PublishMessage);
        var now = vault.Scan().Guides.Single();
        Assert.Equal(2, now.Revision);
        Assert.Contains("Added for revision two.", vault.ReadEntry(now, now.Entries[0]));
        Assert.Empty(GuidePackage.Check(WithGame(now, vault), GuideProfile.V1, me.Id));

        // For looking at the result in the app: COGAS_SITE_E2E_KEEP names a folder that gets a copy of the vault.
        if (Environment.GetEnvironmentVariable("COGAS_SITE_E2E_KEEP") is { Length: > 0 } keep)
            foreach (var file in Directory.GetFiles(vault.Root, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(keep, Path.GetRelativePath(Path.GetDirectoryName(vault.Root)!, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }

        await services.GuideAccount.SignOutAsync();
        await Assert.ThrowsAsync<SiteException>(() => site.MeAsync("not-a-token"));
    }

    static VaultGuide WithGame(VaultGuide guide, GuideVault vault)
    {
        guide.Game ??= vault.Scan().Games.Single();
        return guide;
    }
}
