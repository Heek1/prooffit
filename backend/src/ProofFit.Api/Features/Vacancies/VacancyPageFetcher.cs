using System.Net;

namespace ProofFit.Api.Features.Vacancies;

/// <summary>A page fetch that cannot be used, with a message ready to show to the visitor.</summary>
public class VacancyFetchException(string message) : Exception(message);

/// <param name="Url">Where the page was found, after any redirects.</param>
/// <param name="MediaType">The page's declared type, such as text/html.</param>
/// <param name="Charset">The character set the server declared, if any.</param>
public record FetchedPage(Uri Url, string MediaType, string? Charset, byte[] Body);

/// <summary>
/// Fetches the page a visitor links to. The address is the visitor's choice, so every request,
/// redirects included, goes only to the public web: http or https on the standard ports, no
/// credentials in the address, and (through <see cref="PublicOnlyHandler"/>) only to public IP
/// addresses. Size and time are capped so that a page cannot tie the server up.
/// </summary>
public class VacancyPageFetcher(HttpClient http)
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxRedirects = 3;
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    private static readonly string[] Readable = ["text/html", "application/xhtml+xml", "text/plain"];

    public async Task<FetchedPage> FetchAsync(string address, CancellationToken ct)
    {
        var url = Check(Uri.TryCreate(address.Trim(), UriKind.Absolute, out var parsed) ? parsed : null);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeLimit);
        try
        {
            for (var redirects = 0; ; redirects++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,text/plain;q=0.8");
                request.Headers.AcceptLanguage.ParseAdd("en, uk;q=0.8");

                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

                if (IsRedirect(response.StatusCode))
                {
                    if (redirects == MaxRedirects) throw new VacancyFetchException("The page redirects too many times.");
                    if (response.Headers.Location is not { } location) throw new VacancyFetchException("The page redirects nowhere.");
                    url = Check(new Uri(url, location));
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    throw new VacancyFetchException($"The page could not be opened: the site answered {(int)response.StatusCode}.");

                var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "text/html";
                if (!Readable.Contains(mediaType))
                    throw new VacancyFetchException($"The link is not a web page (it is {mediaType}). Paste the vacancy text instead.");
                if (response.Content.Headers.ContentLength > MaxBytes)
                    throw new VacancyFetchException(TooLarge);

                var body = await ReadCappedAsync(response.Content, timeout.Token);
                return new FetchedPage(url, mediaType, response.Content.Headers.ContentType?.CharSet, body);
            }
        }
        catch (HttpRequestException ex) when (Blocked(ex))
        {
            throw new VacancyFetchException(Private);
        }
        catch (HttpRequestException)
        {
            throw new VacancyFetchException("The site could not be reached. Check the link, or paste the vacancy text instead.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new VacancyFetchException($"The site did not answer within {TimeLimit.TotalSeconds:0} seconds.");
        }
    }

    private const string Private = "The link points to a private network address, which cannot be opened.";
    private static readonly string TooLarge = $"The page is larger than {MaxBytes / (1024 * 1024)} MB.";

    // Everything that can be judged from the address alone, before any request is made.
    private static Uri Check(Uri? url)
    {
        if (url is null || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            throw new VacancyFetchException("Enter a full web address, starting with https://.");
        if (url.UserInfo.Length > 0)
            throw new VacancyFetchException("The link must not contain a user name or password.");
        if (!url.IsDefaultPort)
            throw new VacancyFetchException("Only links on the standard web ports can be opened.");
        if (url.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6
            && IPAddress.TryParse(url.IdnHost.Trim('[', ']'), out var address) && !PublicAddress.IsPublic(address))
            throw new VacancyFetchException(Private);
        return url;
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static bool Blocked(Exception ex)
    {
        for (Exception? inner = ex; inner is not null; inner = inner.InnerException)
            if (inner is BlockedAddressException) return true;
        return false;
    }

    // The declared length can be missing or wrong, so the body is read only up to the cap.
    private static async Task<byte[]> ReadCappedAsync(HttpContent content, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new VacancyFetchException(TooLarge);
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
