using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace ProofFit.Api.Tests.Vacancies;

/// <summary>The web as the vacancy fetcher sees it in tests: pages answered by address.</summary>
public sealed class StubPages : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _pages = new();

    public List<Uri> Requested { get; } = [];

    public void Html(string url, string html) => Add(url, () => Content(html, "text/html; charset=utf-8"));

    public void Add(string url, Func<HttpResponseMessage> answer) => _pages[url] = answer;

    public void Redirect(string from, string to, HttpStatusCode status = HttpStatusCode.Found) =>
        Add(from, () => new HttpResponseMessage(status) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } });

    public static HttpResponseMessage Content(string body, string type)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
        content.Headers.TryAddWithoutValidation("Content-Type", type);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        lock (Requested) Requested.Add(request.RequestUri!);
        return Task.FromResult(_pages.TryGetValue(request.RequestUri!.AbsoluteUri, out var answer)
            ? answer()
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
