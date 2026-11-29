using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using ProofFit.Api.Features.Vacancies;

namespace ProofFit.Api.Tests.Vacancies;

[Collection(ApiCollection.Name)]
public class VacancyFromUrlTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Reads_a_posting_into_a_draft_without_storing_it()
    {
        factory.Pages.Html("https://jobs.example/backend-1", """
            <html><head><title>Backend developer | Jobs</title></head><body>
            <main><h1>Backend developer</h1><p>We are a payments company in Kyiv.</p>
            <ul><li>3+ years with ASP.NET Core</li><li>PostgreSQL in production</li></ul></main>
            </body></html>
            """);

        var response = await _client.PostAsJsonAsync("/api/vacancies/from-url", new { url = "https://jobs.example/backend-1" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var draft = await response.Content.ReadFromJsonAsync<VacancyDraftResponse>();
        Assert.Equal("Backend developer", draft!.Title);
        Assert.Equal("Backend developer\nWe are a payments company in Kyiv.\n- 3+ years with ASP.NET Core\n- PostgreSQL in production", draft.Text);
        Assert.False(draft.Truncated);
    }

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data/", "private network")]
    [InlineData("not a link", "Enter a full web address")]
    public async Task Answers_a_link_it_will_not_open_with_a_message_for_the_url_field(string url, string message)
    {
        var response = await _client.PostAsJsonAsync("/api/vacancies/from-url", new { url });

        var problem = await AssertValidationProblem(response);
        Assert.Contains(message, Assert.Single(problem.Errors["url"]));
    }

    [Fact]
    public async Task Asks_for_the_text_when_the_page_shows_no_posting()
    {
        factory.Pages.Html("https://jobs.example/sign-in", "<body><main><p>Sign in to see this job.</p></main></body>");

        var response = await _client.PostAsJsonAsync("/api/vacancies/from-url", new { url = "https://jobs.example/sign-in" });

        var problem = await AssertValidationProblem(response);
        Assert.Contains("paste it instead", Assert.Single(problem.Errors["url"]));
    }

    private static async Task<HttpValidationProblemDetails> AssertValidationProblem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>())!;
    }
}
