using System.Net;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Analyses.Suggestions;
using ProofFit.Api.Tests.Llm;

namespace ProofFit.Api.Tests.Suggestions;

public class LineSuggesterTests
{
    private static readonly NumberedText Resume = new(
        "Backend developer\nBuilt services in C# and deployed them in containers\nPostgreSQL in production");

    private static readonly RequirementMatch Docker = new(
        "R1", "Docker", Importance.MustHave, 3, MatchStatus.Missing, "Not mentioned.", [], []);

    [Fact]
    public async Task Keeps_a_rewrite_of_a_real_line_that_adds_nothing_the_resume_lacks()
    {
        var llm = new FakeLlmClient("""{ "line": 2, "after": "Built C# services and deployed them in containers to production", "note": "Says where they ran." }""");

        var suggestion = await new LineSuggester(llm).SuggestAsync(Docker, Resume, CancellationToken.None);

        Assert.Equal(2, suggestion.Line);
        Assert.Equal("Built services in C# and deployed them in containers", suggestion.Before);
        Assert.Equal("Built C# services and deployed them in containers to production", suggestion.After);
        Assert.Contains("REQUIREMENT: Docker", Assert.Single(llm.Prompts).User);
    }

    [Fact]
    public void Refuses_a_rewrite_that_names_a_technology_the_resume_never_mentions()
    {
        // "Containers" is in the resume; Docker and Kubernetes are not, so saying them would be inventing.
        var suggestion = LineSuggester.Check(new LineSuggester.Answer(2, "Built C# services and ran them on Docker and Kubernetes", "Names Docker."), Resume);

        Assert.Equal(new LineSuggestion(null, null, null, LineSuggester.Invented), suggestion);
    }

    [Fact]
    public void Offers_no_rewrite_when_the_model_gives_the_line_back_unchanged()
    {
        var suggestion = LineSuggester.Check(new LineSuggester.Answer(3, "  postgresql in   production. ", "Already shows it."), Resume);

        Assert.Equal(new LineSuggestion(null, null, null, LineSuggester.Unchanged), suggestion);
    }

    [Theory]
    [InlineData(0, "anything")]
    [InlineData(9, "a line that does not exist")]
    [InlineData(2, "  ")]
    public void Says_there_is_nothing_to_build_on_without_a_real_line_and_a_rewrite(int line, string after)
    {
        var suggestion = LineSuggester.Check(new LineSuggester.Answer(line, after, "Note."), Resume);

        Assert.Equal(new LineSuggestion(null, null, null, LineSuggester.NothingToBuildOn), suggestion);
    }
}

[Collection(ApiCollection.Name)]
public class SuggestionEndpointTests(ApiFactory factory)
{
    [Fact]
    public async Task Says_a_comparison_that_does_not_exist_is_not_found()
    {
        var response = await factory.CreateClient().PostAsync($"/api/analyses/{Guid.NewGuid()}/requirements/R1/suggestion", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Explains_that_suggestions_need_a_model_when_none_is_configured()
    {
        var client = factory.CreateClient();
        var analysis = await client.AnalyseAsync(
            ["Backend developer", "Built REST APIs with ASP.NET Core"], "Requirements:\n- ASP.NET Core\n- Kubernetes\n- Docker in production");
        var missing = analysis.Result!.Requirements.First(r => r.Status != MatchStatus.Confirmed);

        var response = await client.PostAsync($"/api/analyses/{analysis.Id}/requirements/{missing.Id}/suggestion", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("need a language model", await response.Content.ReadAsStringAsync());
    }
}
