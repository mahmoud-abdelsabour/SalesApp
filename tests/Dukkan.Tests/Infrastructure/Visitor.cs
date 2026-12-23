using System.Net;
using System.Text;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Dukkan.Tests.Infrastructure;

/// <summary>What the app answered.</summary>
public sealed record Reply(HttpStatusCode Status, string Location, string ContentType, string FileName, byte[] Bytes)
{
    private IDocument page;

    public string Text => Encoding.UTF8.GetString(Bytes);
    public IDocument Page => page ??= new HtmlParser().ParseDocument(Text);
    public JsonElement Json => JsonDocument.Parse(Text).RootElement;

    /// <summary>JSON answers: whether it worked, and the message shown to the user.</summary>
    public bool Success => Json.GetProperty("success").GetBoolean();
    public string Message => Json.GetProperty("message").GetString();

    /// <summary>The error texts a form came back with.</summary>
    public string[] Errors => Page.QuerySelectorAll(".validation-summary-errors li, .field-validation-error")
        .Select(e => e.TextContent.Trim()).Where(t => t.Length > 0).Distinct().ToArray();
}

/// <summary>Someone using the app: keeps their cookies and language, like a browser without scripts.</summary>
public sealed class Visitor : IDisposable
{
    private readonly CookieContainer cookies = new();
    private readonly HttpClient http;
    private readonly Uri address;
    private string token;

    public string Username { get; private set; }

    public Visitor(Uri address, string language = "en")
    {
        this.address = address;
        http = new HttpClient(new HttpClientHandler { CookieContainer = cookies, AllowAutoRedirect = false }) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(100) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36");
        Language = language;
    }

    public string Language
    {
        set => cookies.Add(address, new Cookie("lang", value, "/"));
    }

    public IEnumerable<Cookie> Cookies => cookies.GetCookies(address);

    /// <summary>For tests that look at headers.</summary>
    public HttpClient Http => http;

    /// <summary>Signs in; ends the user's other session unless told not to.</summary>
    public async Task<Reply> SignIn(string username, string password = TestData.Password, bool takeOver = true)
    {
        var form = await Get("/Auth/Login");
        var reply = await Send(HttpMethod.Post, "/Auth/Login", new()
        {
            ["__RequestVerificationToken"] = TokenIn(form), ["Username"] = username, ["Password"] = password, ["TakeOver"] = takeOver ? "true" : "false"
        });
        if (reply.Status == HttpStatusCode.Redirect) Username = username;
        token = null;
        return reply;
    }

    public Task<Reply> Get(string path) => Send(HttpMethod.Get, path, null);

    /// <summary>A script's request (jQuery marks them this way).</summary>
    public Task<Reply> GetAjax(string path) => Send(HttpMethod.Get, path, null, true);

    /// <summary>Sends a form with the anti-forgery token, as the app's own pages do.</summary>
    public async Task<Reply> Post(string path, object form = null, bool ajax = false)
    {
        var fields = Fields(form);
        fields["__RequestVerificationToken"] = token ??= await FetchToken();
        return await Send(HttpMethod.Post, path, fields, ajax);
    }

    public Task<Reply> PostWithoutToken(string path, object form = null) => Send(HttpMethod.Post, path, Fields(form));

    public void ForgetToken() => token = null;

    // Every signed-in user can open their own password page, whatever their role
    private async Task<string> FetchToken()
    {
        var mine = await Get("/Users/MyPassword");
        return TokenIn(await Get(mine.Location));
    }

    private static string TokenIn(Reply page) =>
        page.Page.QuerySelector("input[name=__RequestVerificationToken]")?.GetAttribute("value")
        ?? throw new InvalidOperationException("No form on the page: " + page.Status + " " + page.Location);

    private static Dictionary<string, string> Fields(object form) => form switch
    {
        null => new(),
        Dictionary<string, string> ready => new(ready),
        _ => form.GetType().GetProperties().ToDictionary(p => p.Name, p => Convert.ToString(p.GetValue(form), System.Globalization.CultureInfo.InvariantCulture))
    };

    private async Task<Reply> Send(HttpMethod method, string path, Dictionary<string, string> form, bool ajax = false)
    {
        using var request = new HttpRequestMessage(method, path);
        if (form != null) request.Content = new FormUrlEncodedContent(form);
        if (ajax) request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        using var reply = await http.SendAsync(request);
        var location = reply.Headers.Location;
        return new Reply(reply.StatusCode,
            location == null ? null : location.IsAbsoluteUri && location.Host == address.Host ? location.PathAndQuery : location.OriginalString,
            reply.Content.Headers.ContentType?.MediaType,
            reply.Content.Headers.ContentDisposition?.FileName?.Trim('"'),
            await reply.Content.ReadAsByteArrayAsync());
    }

    public void Dispose() => http.Dispose();
}
