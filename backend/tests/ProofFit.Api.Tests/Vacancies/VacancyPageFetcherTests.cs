using System.Net;
using ProofFit.Api.Features.Vacancies;

namespace ProofFit.Api.Tests.Vacancies;

public class VacancyPageFetcherTests
{
    private readonly StubPages _pages = new();

    private VacancyPageFetcher Fetcher => new(new HttpClient(_pages));

    [Fact]
    public async Task Fetches_a_page_and_follows_a_redirect()
    {
        _pages.Redirect("https://jobs.example/j/1", "/jobs/1");
        _pages.Html("https://jobs.example/jobs/1", "<p>Go developer</p>");

        var page = await Fetcher.FetchAsync(" https://jobs.example/j/1 ", CancellationToken.None);

        Assert.Equal(new Uri("https://jobs.example/jobs/1"), page.Url);
        Assert.Equal(("text/html", "utf-8"), (page.MediaType, page.Charset));
    }

    [Theory]
    [InlineData("jobs.example/1", "Enter a full web address")]
    [InlineData("ftp://jobs.example/1", "Enter a full web address")]
    [InlineData("file:///etc/passwd", "Enter a full web address")]
    [InlineData("https://user:secret@jobs.example/1", "user name or password")]
    [InlineData("https://jobs.example:8443/1", "standard web ports")]
    [InlineData("http://127.0.0.1/", "private network")]
    [InlineData("http://169.254.169.254/latest/meta-data/", "private network")]
    [InlineData("http://[::1]/", "private network")]
    [InlineData("http://2130706433/", "private network")]
    [InlineData("http://0x7f000001/", "private network")]
    public async Task Refuses_an_address_it_must_not_open_before_making_any_request(string address, string message)
    {
        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => Fetcher.FetchAsync(address, CancellationToken.None));

        Assert.Contains(message, error.Message);
        Assert.Empty(_pages.Requested);
    }

    [Fact]
    public async Task Refuses_a_redirect_into_the_private_network()
    {
        _pages.Redirect("https://jobs.example/1", "http://169.254.169.254/latest/meta-data/");

        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => Fetcher.FetchAsync("https://jobs.example/1", CancellationToken.None));

        Assert.Contains("private network", error.Message);
        Assert.Equal([new Uri("https://jobs.example/1")], _pages.Requested);
    }

    [Fact]
    public async Task Stops_after_a_few_redirects()
    {
        for (var i = 0; i < 5; i++) _pages.Redirect($"https://jobs.example/{i}", $"https://jobs.example/{i + 1}");

        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => Fetcher.FetchAsync("https://jobs.example/0", CancellationToken.None));

        Assert.Contains("redirects too many times", error.Message);
        Assert.Equal(VacancyPageFetcher.MaxRedirects + 1, _pages.Requested.Count);
    }

    [Fact]
    public async Task Refuses_what_is_not_a_web_page()
    {
        _pages.Add("https://jobs.example/cv.pdf", () => StubPages.Content("%PDF-1.7", "application/pdf"));

        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => Fetcher.FetchAsync("https://jobs.example/cv.pdf", CancellationToken.None));

        Assert.Contains("application/pdf", error.Message);
    }

    [Fact]
    public async Task Stops_reading_a_page_larger_than_the_limit_even_when_it_does_not_say_so()
    {
        _pages.Add("https://jobs.example/big", () =>
        {
            var content = new StreamContent(new UnknownLengthStream(VacancyPageFetcher.MaxBytes + 1));
            content.Headers.TryAddWithoutValidation("Content-Type", "text/html");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => Fetcher.FetchAsync("https://jobs.example/big", CancellationToken.None));

        Assert.Contains("larger than 2 MB", error.Message);
    }

    [Fact]
    public async Task Says_what_the_site_answered_when_the_page_is_missing()
    {
        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => Fetcher.FetchAsync("https://jobs.example/gone", CancellationToken.None));

        Assert.Contains("answered 404", error.Message);
    }

    // The real connection layer, with nothing stubbed: a name that resolves to this machine
    // is refused when the socket would connect, after DNS has answered.
    [Theory]
    [InlineData("http://localhost/")]
    [InlineData("http://localhost./")]
    public async Task Refuses_a_name_that_resolves_to_a_private_address(string address)
    {
        var fetcher = new VacancyPageFetcher(new HttpClient(PublicOnlyHandler.Create()));

        var error = await Assert.ThrowsAsync<VacancyFetchException>(() => fetcher.FetchAsync(address, CancellationToken.None));

        Assert.Contains("private network", error.Message);
    }

    /// <summary>A body of the given size that does not report its length.</summary>
    private sealed class UnknownLengthStream(long size) : Stream
    {
        private long _left = size;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, _left);
            Array.Fill(buffer, (byte)'a', offset, n);
            _left -= n;
            return n;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
