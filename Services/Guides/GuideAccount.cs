namespace Cogas.Services.Guides;

/// <summary>
/// Who is signed in to the guides site on this PC. The token is kept with the other
/// secrets and belongs to one site address: a sign-in for a local test site is never
/// sent to the real one.
/// </summary>
public sealed class GuideAccount
{
    static readonly TimeSpan SignInWait = TimeSpan.FromMinutes(5);

    readonly SettingsService _settings;

    public GuideAccount(SettingsService settings, GuideSite site)
    {
        _settings = settings;
        Site = site;
        Token = settings.GetSecret(TokenKey);
        var saved = settings.Get(AccountKey)?.Split('\n');
        if (Token != null && saved is { Length: 3 }) Account = new SiteAccount(saved[0], saved[1], saved[2]);
        else Token = null;
    }

    public GuideSite Site { get; }
    public SiteAccount? Account { get; private set; }
    public string? Token { get; private set; }
    public bool IsSignedIn => Token != null && Account != null;

    /// <summary>Raised after signing in or out, on whichever thread it happened.</summary>
    public event Action? Changed;

    string TokenKey => "guides_site_token|" + Site.AddressText;
    string AccountKey => "guides_site_account|" + Site.AddressText;

    /// <summary>
    /// Opens the site's sign-in page and waits for the browser to come back to this PC
    /// (authorization code with PKCE, RFC 8252). Nothing is kept unless every step worked.
    /// </summary>
    public async Task<SiteAccount> SignInAsync(Action<string> openBrowser, CancellationToken ct)
    {
        using var listener = new LoopbackListener();
        var (verifier, challenge) = SiteSignIn.Pkce();
        var state = SiteSignIn.State();
        var waiting = listener.WaitForCodeAsync(state, SignInWait, ct);
        openBrowser(Site.AuthorizeUrl(listener.RedirectUri, challenge, state, SiteSignIn.DeviceName()));

        var code = await waiting.ConfigureAwait(false);
        var token = await Site.TokenAsync(code, verifier, listener.RedirectUri, ct).ConfigureAwait(false);
        var account = await Site.MeAsync(token, ct).ConfigureAwait(false);

        _settings.SetSecret(TokenKey, token);
        _settings.Set(AccountKey, string.Join('\n', Clean(account.Id), Clean(account.Username), Clean(account.Name)));
        Token = token;
        Account = account;
        Changed?.Invoke();
        return account;

        static string Clean(string s) => s.Replace('\n', ' ').Replace('\r', ' ');
    }

    /// <summary>Ends this PC's sign-in on the site, and forgets it here whether or not the site heard.</summary>
    public async Task SignOutAsync()
    {
        var token = Token;
        Forget();
        if (token == null) return;
        try
        {
            await Site.RevokeAsync(token).ConfigureAwait(false);
        }
        catch (SiteException)
        {
            // Unreachable, or already revoked there: either way this PC no longer holds it.
        }
    }

    /// <summary>Drops the sign-in without telling the site: it has just said the token is no good.</summary>
    public void Forget()
    {
        if (Token == null && Account == null) return;
        _settings.SetSecret(TokenKey, null);
        _settings.Set(AccountKey, null);
        Token = null;
        Account = null;
        Changed?.Invoke();
    }
}
