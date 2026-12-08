using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace EllieAppointment.Web.Tests.Accounts;

/// <summary>
/// A browser on the admin address: keeps cookies, does not follow redirects (tests check them), and submits the
/// app's server-rendered forms with their anti-forgery token, as a real browser would.
/// </summary>
internal sealed partial class AdminBrowser(WebApplicationFactory<Program> app, string host = "admin.localhost") : IDisposable
{
    private readonly HttpClient _client = app.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri($"http://{host}"),
        AllowAutoRedirect = false,
        HandleCookies = true,
    });

    public CancellationToken CancellationToken { get; } = TestContext.Current.CancellationToken;

    public Task<HttpResponseMessage> GetAsync(string path) => _client.GetAsync(path, CancellationToken);

    public async Task<string> GetPageAsync(string path)
    {
        using var response = await GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {path} should show a page");
        return await response.Content.ReadAsStringAsync(CancellationToken);
    }

    /// <summary>Opens the page at <paramref name="path"/> and submits its form named <paramref name="formName"/>.</summary>
    public async Task<HttpResponseMessage> SubmitAsync(string path, string formName, IReadOnlyDictionary<string, string> fields) =>
        await SubmitLoadedAsync(path, formName, fields, await GetPageAsync(path));

    /// <summary>Submits the form of a page opened earlier, as a browser tab left open does.</summary>
    public async Task<HttpResponseMessage> SubmitLoadedAsync(string path, string formName, IReadOnlyDictionary<string, string> fields, string page)
    {
        var fieldsWithToken = new Dictionary<string, string>(fields)
        {
            ["_handler"] = formName,
            ["__RequestVerificationToken"] = AntiforgeryToken().Match(page).Groups[1].Value,
        };

        using var content = new FormUrlEncodedContent(fieldsWithToken);
        return await _client.PostAsync(path, content, CancellationToken);
    }

    public async Task<string> SubmitForPageAsync(string path, string formName, IReadOnlyDictionary<string, string> fields)
    {
        using var response = await SubmitAsync(path, formName, fields);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(CancellationToken));
    }

    /// <summary>Submits the form and returns where the app redirected to.</summary>
    public async Task<string> SubmitForRedirectAsync(string path, string formName, IReadOnlyDictionary<string, string> fields)
    {
        using var response = await SubmitAsync(path, formName, fields);
        var body = await response.Content.ReadAsStringAsync(CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, $"POST {path} should redirect; it answered: {body}");
        return LocalPath(response.Headers.Location!);
    }

    public async Task<string> RedirectOfAsync(string path)
    {
        using var response = await GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, $"GET {path} should redirect");
        return LocalPath(response.Headers.Location!);
    }

    /// <summary>Signs out through the sign-out form of an admin page.</summary>
    public async Task<string> SignOutAsync(string fromPagePath)
    {
        var page = await GetPageAsync(fromPagePath);
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["returnUrl"] = fromPagePath,
            ["__RequestVerificationToken"] = AntiforgeryToken().Match(page).Groups[1].Value,
        });
        using var response = await _client.PostAsync("/account/logout", content, CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return LocalPath(response.Headers.Location!);
    }

    public void Dispose() => _client.Dispose();

    /// <summary>A redirect within this site as a path and query; anything else as the full address.</summary>
    private string LocalPath(Uri location)
    {
        if (!location.IsAbsoluteUri)
        {
            return location.OriginalString;
        }

        return location.Host == _client.BaseAddress!.Host ? location.PathAndQuery : location.AbsoluteUri;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
