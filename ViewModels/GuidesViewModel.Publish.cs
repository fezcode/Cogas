using System.Reactive;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>Publishing: signing in to the site, sending a guide, taking it down, fetching the site's revision.</summary>
public partial class GuidesViewModel
{
    GuideAccount _account = null!;
    readonly HashSet<Guid> _lookedUp = new();
    readonly Dictionary<Guid, int> _siteRevision = new();
    CancellationTokenSource? _signInCancel;
    bool _replacing;

    void InitPublish()
    {
        _account = _services.GuideAccount;
        _account.Changed += () => _post(RaiseAccount);

        OpenPublishCommand = ReactiveCommand.Create(OpenPublish);
        ClosePublishCommand = ReactiveCommand.Create(() => { IsPublishOpen = false; });
        PublishCommand = ReactiveCommand.CreateFromTask(PublishAsync);
        UnpublishCommand = ReactiveCommand.CreateFromTask(UnpublishAsync);
        PublishAgainCommand = ReactiveCommand.CreateFromTask(PublishAgainAsync);
        GetSiteRevisionCommand = ReactiveCommand.CreateFromTask(GetSiteRevisionAsync);
        OpenOnSiteCommand = ReactiveCommand.Create(() =>
        {
            if (SiteUrl is { } url && Views.Guides.MarkdownView.IsWebLink(url)) OpenUrl(url);
        });
        SignInCommand = ReactiveCommand.CreateFromTask(SignInAsync);
        CancelSignInCommand = ReactiveCommand.Create(() => _signInCancel?.Cancel());
        SignOutCommand = ReactiveCommand.CreateFromTask(SignOutAsync);
    }

    public ReactiveCommand<Unit, Unit> OpenPublishCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> ClosePublishCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> PublishCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> UnpublishCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> PublishAgainCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> GetSiteRevisionCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> OpenOnSiteCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> SignInCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> CancelSignInCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> SignOutCommand { get; private set; } = null!;

    /// <summary>Opens an address in the browser; a test puts a list here instead.</summary>
    public Action<string> OpenUrl { get; set; } = Launcher.OpenUrl;

    /// <summary>The last look at the site for a newer revision; awaited by tests, ignored by the app.</summary>
    public Task SiteCheck { get; private set; } = Task.CompletedTask;

    // ---- the account ----

    public string SiteHost => _account.Site.Address.Authority;
    public bool IsSignedIn => _account.IsSignedIn;
    public string SignedInText => _account.Account is { } a
        ? a.Name == a.Username || a.Username.Length == 0 ? $"Signed in as {a.Name}" : $"Signed in as {a.Name} ({a.Username})"
        : $"Not signed in to {SiteHost}";

    bool _isSigningIn;
    public bool IsSigningIn
    {
        get => _isSigningIn;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isSigningIn, value);
            this.RaisePropertyChanged(nameof(CanSignIn));
        }
    }

    public bool CanSignIn => !IsSignedIn && !IsSigningIn;

    string? _signInMessage;
    public string? SignInMessage
    {
        get => _signInMessage;
        private set
        {
            this.RaiseAndSetIfChanged(ref _signInMessage, value);
            this.RaisePropertyChanged(nameof(HasSignInMessage));
        }
    }

    public bool HasSignInMessage => !string.IsNullOrEmpty(SignInMessage);

    void RaiseAccount()
    {
        this.RaisePropertyChanged(nameof(IsSignedIn));
        this.RaisePropertyChanged(nameof(SignedInText));
        this.RaisePropertyChanged(nameof(CanSignIn));
        RaisePublish();
    }

    public async Task SignInAsync()
    {
        if (!CanSignIn) return;
        IsSigningIn = true;
        SignInMessage = $"Finish signing in on the page that opened in your browser. Accounts on {SiteHost} are by invitation.";
        _signInCancel = new CancellationTokenSource();
        try
        {
            await _account.SignInAsync(OpenUrl, _signInCancel.Token);
            SignInMessage = null;
        }
        catch (OperationCanceledException)
        {
            SignInMessage = null;
        }
        catch (TimeoutException ex)
        {
            SignInMessage = ex.Message;
        }
        catch (SiteException ex)
        {
            SignInMessage = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
        {
            SignInMessage = "Cogas could not wait for the browser on this PC: " + ex.Message;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SignInMessage = "The browser could not be opened: " + ex.Message;
        }
        finally
        {
            _signInCancel.Dispose();
            _signInCancel = null;
            IsSigningIn = false;
        }
    }

    public async Task SignOutAsync()
    {
        SignInMessage = null;
        await _account.SignOutAsync();
    }

    // ---- what the open guide's standing on the site is ----

    GuideOrigin? Origin => Guide?.Origin;
    bool OriginIsThisSite => Origin != null && string.Equals(Origin.Site, _account.Site.AddressText, StringComparison.OrdinalIgnoreCase);

    public bool IsPublished => OriginIsThisSite;
    public bool IsUnpublished => OriginIsThisSite && Origin!.Unpublished;
    public string? SiteUrl => OriginIsThisSite ? Origin!.Url : null;
    public bool CanUnpublish => IsPublished && !IsUnpublished && IsSignedIn && !IsPublishing;
    public bool CanPublishAgain => IsUnpublished && IsSignedIn && !IsPublishing;

    public string PublishButtonText =>
        !IsPublished ? "Publish"
        : IsUnpublished ? "Unpublished"
        : Guide!.HasUnpublishedChanges ? "Publish changes"
        : "On the site";

    public string PublishedText => !IsPublished ? ""
        : $"Revision {Origin!.PublishedRevision} is on {SiteHost} since {Origin.Published.ToLocalTime():d MMM yyyy}" +
          (IsUnpublished ? ", taken down for now." : ".");

    /// <summary>
    /// The site holds a revision this PC has no record of: a later one, or any at all for a
    /// copy that does not know it was published (the answer to an upload never arrived, say).
    /// </summary>
    public bool HasNewerRevision =>
        Guide is { IsCommunity: false } && (Origin == null || OriginIsThisSite) &&
        _siteRevision.TryGetValue(Guide.Id, out var n) && n > (Origin?.PublishedRevision ?? 0);

    public string NewerRevisionText => !HasNewerRevision ? ""
        : Origin == null
            ? $"The site already has revision {_siteRevision[Guide!.Id]} of this guide, and this copy has no record of publishing it. " +
              "Take the site's revision first; then your changes can go on top of it."
            : $"The site has revision {_siteRevision[Guide!.Id]} of this guide; this PC has {Origin.PublishedRevision}. " +
              "A correction was accepted there, or it was published from another PC.";

    bool _isPublishOpen;
    public bool IsPublishOpen { get => _isPublishOpen; private set => this.RaiseAndSetIfChanged(ref _isPublishOpen, value); }

    bool _isPublishing;
    public bool IsPublishing
    {
        get => _isPublishing;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isPublishing, value);
            RaisePublish();
        }
    }

    List<string> _publishProblems = new();
    public List<string> PublishProblems
    {
        get => _publishProblems;
        private set
        {
            this.RaiseAndSetIfChanged(ref _publishProblems, value);
            this.RaisePropertyChanged(nameof(HasPublishProblems));
            this.RaisePropertyChanged(nameof(CanPublish));
        }
    }

    public bool HasPublishProblems => PublishProblems.Count > 0;

    string _publishSummary = "";
    public string PublishSummary { get => _publishSummary; private set => this.RaiseAndSetIfChanged(ref _publishSummary, value); }

    string? _publishMessage;
    public string? PublishMessage
    {
        get => _publishMessage;
        private set
        {
            this.RaiseAndSetIfChanged(ref _publishMessage, value);
            this.RaisePropertyChanged(nameof(HasPublishMessage));
        }
    }

    public bool HasPublishMessage => !string.IsNullOrEmpty(PublishMessage);

    public string LicenceText =>
        "Publishing releases this guide under CC BY-SA 4.0: anyone may share and adapt it, with credit to you and under the same licence.";

    public bool CanPublish =>
        Guide != null && !IsEditing && IsSignedIn && !IsPublishing && !HasPublishProblems && !HasNewerRevision &&
        (Guide.HasUnpublishedChanges || !IsPublished);

    void RaisePublish()
    {
        foreach (var name in new[]
                 {
                     nameof(IsPublished), nameof(IsUnpublished), nameof(SiteUrl), nameof(CanUnpublish), nameof(CanPublishAgain),
                     nameof(PublishButtonText), nameof(PublishedText), nameof(IsCommunityGuide), nameof(CanEditGuide), nameof(CommunityText), nameof(HasNewerRevision), nameof(NewerRevisionText), nameof(CanPublish),
                 })
            this.RaisePropertyChanged(name);
    }

    /// <summary>Called whenever another guide (or a fresh read of the same one) is on screen.</summary>
    void GuideChangedForSite()
    {
        if (Guide == null || Guide.IsCommunity) IsPublishOpen = false;
        else if (IsPublishOpen) RefreshPublishChecks();
        RaisePublish();

        // Someone else's guide is updated from its row in "From other players".
        if (Guide is not { IsCommunity: false } guide || !OriginIsThisSite || Origin!.Unpublished || !_lookedUp.Add(guide.Id)) return;
        SiteCheck = LookForNewerAsync(guide.Id);
    }

    async Task LookForNewerAsync(Guid id)
    {
        try
        {
            if (await _account.Site.GuideAsync(id) is not { } there) return;
            _post(() =>
            {
                _siteRevision[id] = there.Revision;
                RaisePublish();
            });
        }
        catch (SiteException)
        {
            // Offline or the site is down: reading a guide never depends on it.
        }
    }

    void OpenPublish()
    {
        if (Guide == null || IsEditing || Guide.IsCommunity) return;
        PublishMessage = null;
        RefreshPublishChecks();
        IsPublishOpen = true;
    }

    void RefreshPublishChecks()
    {
        if (Guide is not { } guide) return;
        var problems = new List<string>();
        if (Origin != null && !OriginIsThisSite)
            problems.Add($"This guide is recorded as published on {Origin.Site}, so it can only be updated there.");
        try
        {
            problems.AddRange(GuidePackage.Check(guide, _profile, _account.Account?.Id ?? guide.Author.Id ?? "").Select(p => p.Message));
            var s = GuidePackage.Summarize(guide);
            PublishSummary = $"{Count(s.Entries, "entry", "entries")}, {(s.Pictures == 0 ? "no pictures" : Count(s.Pictures, "picture", "pictures"))}, {Size(s.Bytes)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add("The guide's files could not be read: " + ex.Message);
        }
        PublishProblems = problems;

        static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
        static string Size(long bytes) => bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / 1048576.0:0.0} MB";
    }

    // ---- publishing ----

    public async Task PublishAsync()
    {
        if (Guide is not { IsCommunity: false } guide || _vault is not { } vault || IsPublishing || IsEditing || IsGettingSiteGuide) return;
        IsPublishOpen = true;
        PublishMessage = null;
        RefreshPublishChecks();
        if (_account.Token is not { } token || _account.Account is not { } me)
        {
            PublishMessage = $"Sign in to {SiteHost} first.";
            return;
        }
        if (!CanPublish) return;

        var file = Path.Combine(guide.Folder, "guide.piml");
        byte[]? fileBefore = null;
        var (authorBefore, revisionBefore) = (guide.Author, guide.Revision);
        IsPublishing = true;
        try
        {
            // The package says who publishes it and which revision it is; neither is kept if the site says no.
            fileBefore = File.ReadAllBytes(file);
            guide.Author = guide.Author with { Id = me.Id };
            guide.Revision = guide.Origin is { } o ? Math.Max(guide.Revision, o.PublishedRevision + 1) : 1;
            vault.SaveGuide(guide, touch: false);

            var package = await Task.Run(() => GuidePackage.Build(guide));
            if (package.LongLength > GuidePackage.MaxUploadBytes)
                throw new SiteException("too_large", "The guide is larger than the site takes in one upload.");

            var result = await _account.Site.PublishAsync(token, package);

            guide.Revision = result.Revision;
            guide.Origin = new GuideOrigin(_account.Site.AddressText, result.Url, result.Revision, result.Published);
            fileBefore = null; // from here on the publish happened; nothing is rolled back
            vault.SaveGuide(guide, touch: false);
            _siteRevision[guide.Id] = result.Revision;
            _lookedUp.Add(guide.Id);
            PublishMessage = $"Published. Revision {result.Revision} is on {SiteHost}.";
        }
        catch (SiteException ex)
        {
            PublishMessage = Explain(ex);
            if (ex.Code == "behind" && ex.Latest is { } latest)
            {
                // Recorded against what this PC last published, so the offer to fetch it shows.
                _siteRevision[guide.Id] = latest;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PublishMessage = "The guide could not be prepared: " + ex.Message;
        }
        finally
        {
            if (fileBefore != null)
            {
                guide.Author = authorBefore;
                guide.Revision = revisionBefore;
                try { GuideFiles.WriteAtomic(file, fileBefore); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            _stamp = vault.Stamp();
            IsPublishing = false;
            RaiseGuideHeader();
        }
    }

    string Explain(SiteException ex)
    {
        if (ex.SignedOut)
        {
            _account.Forget();
            return $"{SiteHost} no longer accepts this PC's sign-in. Sign in again, then publish.";
        }
        var text = ex.Message;
        if (ex.File != null && !text.Contains(ex.File)) text += $" ({ex.File})";
        if (ex.RetryAfter is { } wait && wait > TimeSpan.Zero)
            text += wait.TotalMinutes >= 2 ? $" Try again in {Math.Ceiling(wait.TotalMinutes):0} minutes." : " Try again in a moment.";
        return text;
    }

    public Task UnpublishAsync() => SetUnpublishedAsync(true);
    public Task PublishAgainAsync() => SetUnpublishedAsync(false);

    async Task SetUnpublishedAsync(bool unpublished)
    {
        if (Guide is not { IsCommunity: false } guide || _vault is not { } vault || !IsPublished || IsPublishing || IsGettingSiteGuide) return;
        if (_account.Token is not { } token)
        {
            PublishMessage = $"Sign in to {SiteHost} first.";
            return;
        }
        IsPublishing = true;
        PublishMessage = null;
        try
        {
            if (unpublished) await _account.Site.UnpublishAsync(token, guide.Id);
            else await _account.Site.PublishAgainAsync(token, guide.Id);
            guide.Origin = guide.Origin! with { Unpublished = unpublished };
            vault.SaveGuide(guide, touch: false);
            _stamp = vault.Stamp();
            PublishMessage = unpublished
                ? "Taken down. Readers no longer see it; its reviews and corrections are kept."
                : "Readers can see it again.";
        }
        catch (SiteException ex)
        {
            PublishMessage = Explain(ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PublishMessage = "The site was told, but the guide's file could not be updated: " + ex.Message;
        }
        finally
        {
            IsPublishing = false;
        }
    }

    /// <summary>
    /// Replaces this PC's copy with the site's latest revision. The copy it replaces goes
    /// to the Recycle Bin, edits made since the last publish included.
    /// </summary>
    public async Task GetSiteRevisionAsync()
    {
        if (Guide is not { } guide || _vault is not { } vault || IsPublishing || IsEditing || IsGettingSiteGuide) return;
        IsPublishing = true;
        PublishMessage = null;
        try
        {
            var there = await _account.Site.GuideAsync(guide.Id)
                        ?? throw new SiteException("gone", "The guide is not on the site any more.");
            var package = await _account.Site.PackageAsync(guide.Id, there.Revision);
            var origin = new GuideOrigin(_account.Site.AddressText, there.Url, there.Revision, DateTime.UtcNow);
            // On this thread: the Recycle Bin may ask a question, and the game's list of guides is what the page shows.
            vault.ReplaceGuide(guide, package, origin);

            _siteRevision[guide.Id] = there.Revision;
            _replacing = true;
            try { Reload(); }
            finally { _replacing = false; }
            PublishMessage = $"This PC now has revision {there.Revision} from the site. The copy it replaced is in the Recycle Bin.";
        }
        catch (SiteException ex)
        {
            PublishMessage = Explain(ex);
        }
        catch (InvalidDataException ex)
        {
            PublishMessage = "The site's copy was not used: " + ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PublishMessage = "The site's copy could not be put in place: " + ex.Message;
        }
        finally
        {
            IsPublishing = false;
        }
    }
}
