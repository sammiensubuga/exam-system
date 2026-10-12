using System.Net;
using System.Text.RegularExpressions;

namespace ExamSystem.IntegrationTests.Infrastructure;

// A cookie-keeping HTTP client that behaves like one browser tab: it logs in through the
// real login form and sends the anti-forgery token the way the app's own pages and JS do.
// Redirects are NOT followed, so every test can assert exactly what the server answered.
public sealed partial class Browser : IDisposable
{
    private readonly HttpClient _client;
    private string? _token;

    public Browser(ExamAppFactory factory)
    {
        _client = factory.CreateBrowserClient();
    }

    public TestUser? User { get; private set; }

    public static async Task<Browser> LoggedInAsync(ExamAppFactory factory, TestUser user)
    {
        var browser = new Browser(factory);
        await browser.LogInAsync(user);
        return browser;
    }

    // Through the real /Account/Login form: GET the page, read its anti-forgery token,
    // POST the form. A successful login answers 302 to the home page.
    public async Task<HttpResponseMessage> SubmitLoginFormAsync(string email, string password)
    {
        var page = await GetStringAsync("/Account/Login");
        var token = ExtractToken(page)
            ?? throw new InvalidOperationException("The login page has no anti-forgery token.");

        return await _client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = token
        }));
    }

    public async Task LogInAsync(TestUser user)
    {
        var response = await SubmitLoginFormAsync(user.Email, user.Password);
        if (response.StatusCode != HttpStatusCode.Redirect)
        {
            throw new InvalidOperationException($"Test login for {user.Role} failed: HTTP {(int)response.StatusCode}.");
        }

        User = user;
        _token = null; // a request token is bound to the signed-in user, so fetch a fresh one
    }

    public Task<HttpResponseMessage> GetAsync(string url) => _client.GetAsync(url);

    public async Task<string> GetStringAsync(string url)
    {
        var response = await _client.GetAsync(url);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"GET {url} returned HTTP {(int)response.StatusCode}, expected 200.");
        }

        return await response.Content.ReadAsStringAsync();
    }

    // A form POST with a valid anti-forgery token, as a page's own form would send it.
    public async Task<HttpResponseMessage> PostFormAsync(string url, IDictionary<string, string?>? fields = null)
    {
        var token = await TokenAsync();
        var values = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", token)
        };
        values.AddRange((fields ?? new Dictionary<string, string?>())
            .Where(f => f.Value != null)
            .Select(f => new KeyValuePair<string, string>(f.Key, f.Value!)));

        return await _client.PostAsync(url, new FormUrlEncodedContent(values));
    }

    // A multipart POST with the token in the header, as take-exam.js sends ProctorEvent.
    public async Task<HttpResponseMessage> PostMultipartAsync(string url, IDictionary<string, string> fields,
        (string Field, string FileName, byte[] Bytes, string ContentType)? file = null)
    {
        var content = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            content.Add(new StringContent(value), key);
        }

        if (file is { } f)
        {
            var bytes = new ByteArrayContent(f.Bytes);
            bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(f.ContentType);
            content.Add(bytes, f.Field, f.FileName);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        request.Headers.Add("RequestVerificationToken", await TokenAsync());
        return await _client.SendAsync(request);
    }

    // A form POST with NO anti-forgery token at all (cookies are still sent).
    public Task<HttpResponseMessage> PostFormWithoutTokenAsync(string url, IDictionary<string, string?> fields) =>
        _client.PostAsync(url, new FormUrlEncodedContent(fields
            .Where(f => f.Value != null)
            .Select(f => new KeyValuePair<string, string>(f.Key, f.Value!))));

    // Every signed-in page carries a token in the layout's log-out form.
    private async Task<string> TokenAsync()
    {
        if (_token == null)
        {
            var page = await GetStringAsync("/");
            _token = ExtractToken(page)
                ?? throw new InvalidOperationException("No anti-forgery token found on the home page.");
        }

        return _token;
    }

    public static string? ExtractToken(string html)
    {
        var match = TokenInput().Match(html);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    public void Dispose() => _client.Dispose();
}
