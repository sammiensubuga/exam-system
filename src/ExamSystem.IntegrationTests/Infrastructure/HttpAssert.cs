using System.Net;

namespace ExamSystem.IntegrationTests.Infrastructure;

public static class HttpAssert
{
    public static void Status(HttpStatusCode expected, HttpResponseMessage response, string? context = null)
    {
        Assert.True(response.StatusCode == expected,
            $"{context ?? response.RequestMessage?.RequestUri?.PathAndQuery}: expected HTTP {(int)expected} {expected}, " +
            $"got {(int)response.StatusCode} {response.StatusCode} (Location: {response.Headers.Location}).");
    }

    // A 302 whose target path starts with the given path, e.g. "/Account/Login".
    public static void RedirectsTo(string path, HttpResponseMessage response, string? context = null)
    {
        Status(HttpStatusCode.Redirect, response, context);
        var location = response.Headers.Location!;
        var target = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        Assert.True(target.StartsWith(path, StringComparison.OrdinalIgnoreCase),
            $"{context}: expected a redirect to {path}, got {target}.");
    }
}
