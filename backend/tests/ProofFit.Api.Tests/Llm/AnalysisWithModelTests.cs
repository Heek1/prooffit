using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProofFit.Api.Domain;
using System.Net.Http.Json;
using ProofFit.Api.Features.Llm;
using ProofFit.Api.Features.Usage;

namespace ProofFit.Api.Tests.Llm;

/// <summary>Analyses with a model configured: the same API and database, with Gemini replaced by a stub.</summary>
[Collection(ApiCollection.Name)]
public class AnalysisWithModelTests(ApiFactory factory)
{
    private const string Vacancy = """
        Requirements:
        - Kubernetes in production
        - Team leadership is a plus
        - Docker
        """;

    // The first line differs per test: identical documents would be answered with an
    // earlier report, and each test here needs the model to be asked.
    private static string[] Resume(string who) => [$"Platform engineer, {who}", "Containerised services with Docker"];

    private readonly StubGemini _gemini = new();

    [Fact]
    public async Task The_model_proposes_and_the_validator_discards_what_it_cannot_back_up()
    {
        _gemini.ExtractAnswer = """
            { "requirements": [
                { "text": "Kubernetes in production", "importance": "must", "line": 2 },
                { "text": "Team leadership", "importance": "nice", "line": 3 },
                { "text": "Docker", "importance": "must", "line": 4 }
            ] }
            """;
        // The model claims Kubernetes on the strength of a line that does not exist, and
        // leadership on a GitHub fact that was never gathered. Only Docker is real.
        _gemini.MatchAnswer = """
            { "matches": [
                { "requirementId": "R1", "status": "confirmed", "reason": "Kubernetes experience on line 7.", "evidence": [{ "line": 7, "quote": "Kubernetes" }], "gitHubFacts": [] },
                { "requirementId": "R2", "status": "partial", "reason": "Leads projects on GitHub.", "evidence": [], "gitHubFacts": ["G9"] },
                { "requirementId": "R3", "status": "confirmed", "reason": "Containerised services with Docker.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }
            ] }
            """;

        var analysis = await WithModel().AnalyseAsync(Resume("the validator test"), Vacancy);

        Assert.Equal(AnalysisStatus.Completed, analysis.Status);
        Assert.Equal("gemini-test", analysis.Engine);

        var result = analysis.Result!;
        Assert.Null(result.EngineNote);
        Assert.Equal(
            [MatchStatus.Missing, MatchStatus.Missing, MatchStatus.Confirmed],
            result.Requirements.Select(r => r.Status));
        Assert.Equal("No line in the resume or fact from GitHub supports this.", result.Requirements[0].Reason);
        Assert.Equal("Containerised services with Docker.", result.Requirements[2].Reason);
        Assert.Equal([2], result.Requirements[2].ResumeLines);

        // Two must-haves and a nice-to-have, with one must-have proven: 2 of 5.
        Assert.Equal(40, result.Score);

        Assert.Equal(
            new LlmUsage("gemini-test", 2, 2 * StubGemini.InputTokens, 2 * StubGemini.OutputTokens, result.Usage!.DurationMs),
            result.Usage);
    }

    [Fact]
    public async Task The_keyword_engine_steps_in_when_the_model_is_unavailable()
    {
        _gemini.Refuse = true;

        var analysis = await WithModel().AnalyseAsync(Resume("the outage test"), Vacancy);

        Assert.Equal(AnalysisStatus.Completed, analysis.Status);
        Assert.Equal("keyword", analysis.Engine);

        var result = analysis.Result!;
        Assert.Equal("The language model was unavailable, so this report was produced by keyword matching.", result.EngineNote);
        Assert.Null(result.Usage);
        Assert.Equal(
            [MatchStatus.Missing, MatchStatus.Missing, MatchStatus.Confirmed],
            result.Requirements.Select(r => r.Status));
    }

    [Fact]
    public async Task The_keyword_engine_finishes_the_job_when_the_model_fails_halfway()
    {
        _gemini.ExtractAnswer = """{ "requirements": [{ "text": "Docker", "importance": "must", "line": 4 }] }""";
        _gemini.MatchAnswer = "I could not decide.";

        var analysis = await WithModel().AnalyseAsync(Resume("the halfway test"), Vacancy);

        Assert.Equal("keyword", analysis.Engine);
        var result = analysis.Result!;
        Assert.NotNull(result.EngineNote);
        // The requirement the model extracted is kept and matched by keyword.
        var docker = Assert.Single(result.Requirements);
        Assert.Equal(("Docker", MatchStatus.Confirmed), (docker.Text, docker.Status));
    }

    [Fact]
    public async Task Comparing_the_same_documents_again_reuses_the_report_without_calling_the_model()
    {
        _gemini.ExtractAnswer = """{ "requirements": [{ "text": "Docker", "importance": "must", "line": 4 }] }""";
        _gemini.MatchAnswer = """
            { "matches": [{ "requirementId": "R1", "status": "confirmed", "reason": "Line 2.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }] }
            """;
        var client = WithModel();

        var first = await client.AnalyseAsync(Resume("the reuse test"), Vacancy);
        var callsAfterFirst = _gemini.Requests.Count;
        var second = await client.AnalyseAsync(Resume("the reuse test"), Vacancy);

        Assert.Equal(2, callsAfterFirst);
        Assert.Equal(callsAfterFirst, _gemini.Requests.Count);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(AnalysisStatus.Completed, second.Status);
        Assert.Equal(first.Engine, second.Engine);
        Assert.Equal(first.Result!.Score, second.Result!.Score);
        Assert.Equal(first.Result.Requirements.Select(r => r.Status), second.Result.Requirements.Select(r => r.Status));
        // The first report says what it cost; the copy cost nothing.
        Assert.NotNull(first.Result.Usage);
        Assert.Null(second.Result.Usage);
    }

    [Fact]
    public async Task A_report_made_while_the_model_was_down_is_not_reused()
    {
        _gemini.Refuse = true;
        var client = WithModel();
        await client.AnalyseAsync(Resume("the retry test"), Vacancy);

        _gemini.Refuse = false;
        _gemini.ExtractAnswer = """{ "requirements": [{ "text": "Docker", "importance": "must", "line": 4 }] }""";
        _gemini.MatchAnswer = """
            { "matches": [{ "requirementId": "R1", "status": "confirmed", "reason": "Line 2.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }] }
            """;
        var retried = await client.AnalyseAsync(Resume("the retry test"), Vacancy);

        // The model is back, so the comparison is made again rather than copied.
        Assert.Equal("gemini-test", retried.Engine);
        Assert.Null(retried.Result!.EngineNote);
    }

    [Fact]
    public async Task The_second_provider_answers_when_gemini_cannot()
    {
        _gemini.Refuse = true;
        _second.ExtractAnswer = """{ "requirements": [{ "text": "Docker", "importance": "must", "line": 4 }] }""";
        _second.MatchAnswer = """
            { "matches": [{ "requirementId": "R1", "status": "confirmed", "reason": "Line 2.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }] }
            """;

        var analysis = await WithModel(gemini: true, second: true).AnalyseAsync(Resume("the second provider test"), Vacancy);

        // Both calls went to Gemini first, then to the second provider, and the report is the model's.
        Assert.Equal(2, _gemini.Requests.Count);
        Assert.Equal(2, _second.Requests.Count);
        Assert.Equal("gpt-test", analysis.Engine);
        var result = analysis.Result!;
        Assert.Null(result.EngineNote);
        Assert.Equal(MatchStatus.Confirmed, Assert.Single(result.Requirements).Status);
        Assert.Equal(("gpt-test", 2), (result.Usage!.Model, result.Usage.Calls));
    }

    [Fact]
    public async Task The_second_provider_alone_turns_the_model_engine_on()
    {
        _second.ExtractAnswer = """{ "requirements": [{ "text": "Docker", "importance": "must", "line": 4 }] }""";
        _second.MatchAnswer = """
            { "matches": [{ "requirementId": "R1", "status": "confirmed", "reason": "Line 2.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }] }
            """;

        var analysis = await WithModel(gemini: false, second: true).AnalyseAsync(Resume("the local model test"), Vacancy);

        Assert.Equal("gpt-test", analysis.Engine);
        Assert.Empty(_gemini.Requests);
        Assert.Equal(2, _second.Requests.Count);
    }

    [Fact]
    public async Task The_keyword_engine_steps_in_when_every_provider_fails()
    {
        _gemini.Refuse = true;
        _second.Refuse = true;

        var analysis = await WithModel(gemini: true, second: true).AnalyseAsync(Resume("the double outage test"), Vacancy);

        Assert.Equal("keyword", analysis.Engine);
        Assert.NotNull(analysis.Result!.EngineNote);
    }

    [Fact]
    public async Task Every_call_is_kept_for_the_usage_page_with_failures_and_fallbacks()
    {
        _gemini.Refuse = true;
        _second.ExtractAnswer = """{ "requirements": [{ "text": "Docker", "importance": "must", "line": 4 }] }""";
        _second.MatchAnswer = """
            { "matches": [{ "requirementId": "R1", "status": "confirmed", "reason": "Line 2.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }] }
            """;
        // Names of their own, so calls from the other tests in this database do not count here.
        var client = WithModel(gemini: true, second: true, geminiModel: "gemini-usage", secondModel: "gpt-usage");

        await client.AnalyseAsync(Resume("the usage test"), Vacancy);

        // Calls are stored in the background, a moment after the analysis.
        UsageSummary? summary = null;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            summary = await client.GetFromJsonAsync<UsageSummary>("/api/usage?days=1", ApiJson.Options);
            if (summary!.Models.Count(m => m.Model.EndsWith("-usage", StringComparison.Ordinal)) == 2) break;
            await Task.Delay(100);
        }

        var gemini = summary!.Models.Single(m => m.Model == "gemini-usage").Figures;
        var second = summary.Models.Single(m => m.Model == "gpt-usage").Figures;
        Assert.Equal((2, 2, 0, 0L), (gemini.Calls, gemini.Failed, gemini.FellBack, gemini.InputTokens));
        Assert.Equal((2, 0, 2), (second.Calls, second.Failed, second.FellBack));
        Assert.True(second.InputTokens > 0);
    }

    [Fact]
    public async Task The_usage_page_covers_one_to_thirty_days()
    {
        var response = await factory.CreateClient().GetAsync("/api/usage?days=31");

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    private readonly StubOpenAi _second = new();

    [Fact]
    public async Task The_model_judges_requirements_in_batches_and_the_report_holds_them_all()
    {
        _gemini.ExtractAnswer = """
            { "requirements": [
                { "text": "Kubernetes in production", "importance": "must", "line": 2 },
                { "text": "Team leadership", "importance": "nice", "line": 3 },
                { "text": "Docker", "importance": "must", "line": 4 }
            ] }
            """;
        // One answer for all three; each batch reads the verdicts for its own requirements.
        _gemini.MatchAnswer = """
            { "matches": [
                { "requirementId": "R1", "status": "missing", "reason": "Not shown.", "evidence": [], "gitHubFacts": [] },
                { "requirementId": "R2", "status": "missing", "reason": "Not shown.", "evidence": [], "gitHubFacts": [] },
                { "requirementId": "R3", "status": "confirmed", "reason": "Docker on line 2.", "evidence": [{ "line": 2, "quote": "Docker" }], "gitHubFacts": [] }
            ] }
            """;

        var analysis = await WithModel(batchSize: 2).AnalyseAsync(Resume("the batch test"), Vacancy);

        // One call to read the vacancy, then two to match: requirements 1 and 2, then 3.
        Assert.Equal(3, _gemini.Requests.Count);
        Assert.Equal("gemini-test", analysis.Engine);
        Assert.Equal(["R1", "R2", "R3"], analysis.Result!.Requirements.Select(r => r.Id));
        Assert.Equal(MatchStatus.Confirmed, analysis.Result.Requirements[2].Status);
        Assert.Null(analysis.Interim);
    }

    private HttpClient WithModel(
        bool gemini = true, bool second = false, string geminiModel = "gemini-test", string secondModel = "gpt-test", int? batchSize = null) => factory
        .WithWebHostBuilder(builder =>
        {
            if (gemini) builder.UseSetting("Llm:ApiKey", "test-key");
            builder.UseSetting("Llm:Model", geminiModel);
            if (batchSize is { } size) builder.UseSetting("Llm:MatchBatchSize", size.ToString());
            if (second)
            {
                builder.UseSetting("Llm:Fallback:BaseUrl", "https://api.example.test/v1/");
                builder.UseSetting("Llm:Fallback:Model", secondModel);
            }
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient<GeminiClient>().ConfigurePrimaryHttpMessageHandler(() => _gemini);
                services.AddHttpClient<OpenAiCompatibleClient>().ConfigurePrimaryHttpMessageHandler(() => _second);
            });
        })
        .CreateClient();
}
