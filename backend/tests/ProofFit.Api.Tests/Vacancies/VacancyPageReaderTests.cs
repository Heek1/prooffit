using System.Text;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Vacancies;

namespace ProofFit.Api.Tests.Vacancies;

public class VacancyPageReaderTests
{
    private static VacancyDraft Read(string html, string type = "text/html") =>
        VacancyPageReader.Read(new FetchedPage(new Uri("https://jobs.example/1"), type, "utf-8", Encoding.UTF8.GetBytes(html)));

    [Fact]
    public void Reads_the_job_posting_data_a_board_embeds()
    {
        var draft = Read("""
            <html><head><title>Jobs board</title>
            <script type="application/ld+json">
              { "@context": "https://schema.org", "@type": "JobPosting", "title": "Backend developer",
                "description": "<p>We build payments.</p><ul><li>ASP.NET Core</li><li>PostgreSQL</li></ul>" }
            </script></head>
            <body><nav>Home</nav><p>Unrelated page text</p></body></html>
            """);

        Assert.Equal("Backend developer", draft.Title);
        Assert.Equal("We build payments.\n- ASP.NET Core\n- PostgreSQL", draft.Text);
    }

    [Fact]
    public void Finds_the_posting_in_a_graph_and_decodes_html_escaped_twice()
    {
        var draft = Read("""
            <script type="application/ld+json">{ "@graph": [ { "@type": "Organization" },
              { "@type": ["JobPosting"], "title": "QA", "description": "&lt;p&gt;Playwright and TypeScript&lt;/p&gt;" } ] }</script>
            """);

        Assert.Equal(("QA", "Playwright and TypeScript"), (draft.Title, draft.Text));
    }

    [Fact]
    public void Reads_the_main_content_without_navigation_scripts_or_footer()
    {
        var draft = Read("""
            <html><head><meta property="og:title" content="Frontend engineer at Acme"><script>track()</script></head>
            <body>
              <header>Acme careers</header><nav><a>Jobs</a></nav>
              <main>
                <h1>Frontend engineer</h1>
                <p>You will   build the
                   customer portal.</p>
                <h2>Requirements</h2>
                <ul><li>React</li><li>TypeScript<br>and tests</li></ul>
              </main>
              <footer>© Acme</footer>
            </body></html>
            """);

        Assert.Equal("Frontend engineer at Acme", draft.Title);
        Assert.Equal("Frontend engineer\nYou will build the customer portal.\nRequirements\n- React\n- TypeScript\nand tests", draft.Text);
    }

    [Fact]
    public void Ignores_job_posting_data_it_cannot_read()
    {
        var draft = Read("""<script type="application/ld+json">{ not json</script><body><h1>Data engineer</h1><p>Airflow</p></body>""");

        Assert.Equal(("Data engineer", "Data engineer\nAirflow"), (draft.Title, draft.Text));
    }

    [Fact]
    public void Keeps_plain_text_as_it_is()
    {
        var draft = Read("Python developer\r\nDjango, PostgreSQL", "text/plain");

        Assert.Equal(("", "Python developer\nDjango, PostgreSQL", false), (draft.Title, draft.Text, draft.Truncated));
    }

    [Fact]
    public void Cuts_a_long_page_at_the_last_whole_line_that_fits()
    {
        var line = new string('x', 99);
        var draft = Read(string.Join('\n', Enumerable.Repeat(line, 300)), "text/plain");

        Assert.True(draft.Truncated);
        Assert.True(draft.Text.Length <= Limits.VacancyTextMaxLength);
        Assert.All(draft.Text.Split('\n'), part => Assert.Equal(line, part));
    }
}
