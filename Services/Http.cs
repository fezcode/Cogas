namespace Cogas.Services;

public static class Http
{
    public static readonly HttpClient Client = Create();

    static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        // Wikimedia's API policy requires a descriptive agent with a contact URL.
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Cogas/0.4 (+https://github.com/fezcode/Cogas)");
        return c;
    }
}
