using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Llm;

namespace ProofFit.Api.Tests.Llm;

public class OpenAiCompatibleClientTests
{
    private static readonly JsonNode Schema = JsonNode.Parse("""
        {
          "type": "object",
          "properties": { "requirements": { "type": "array", "items": { "type": "string" } } }
        }
        """)!;

    private readonly StubOpenAi _server = new();
    private readonly LlmUsageRecorder _usage = new();

    private record Answer(List<string> Requirements);

    [Fact]
    public async Task Returns_the_models_json_as_the_requested_type()
    {
        _server.ExtractAnswer = """{ "requirements": ["Docker", "Kafka"] }""";

        var answer = await Generate();

        Assert.Equal(["Docker", "Kafka"], answer.Requirements);
    }

    [Fact]
    public async Task Sends_the_prompt_as_chat_messages_and_asks_for_json_in_the_schemas_shape()
    {
        await Generate();

        var (url, authorization, body) = Assert.Single(_server.Requests);
        Assert.Equal("https://api.example.test/v1/chat/completions", url);
        Assert.Equal("Bearer test-key", authorization);
        Assert.Equal("gpt-test", (string?)body["model"]);
        Assert.Equal(0, (int)body["temperature"]!);
        Assert.Equal(("system", "You are a careful reader."), ((string?)body["messages"]![0]!["role"], (string?)body["messages"]![0]!["content"]));
        Assert.Equal(("user", "The posting."), ((string?)body["messages"]![1]!["role"], (string?)body["messages"]![1]!["content"]));

        var format = body["response_format"]!;
        Assert.Equal("json_schema", (string?)format["type"]);
        Assert.Equal("extract", (string?)format["json_schema"]!["name"]);
        // Standard JSON Schema, as the prompt wrote it.
        Assert.Equal("array", (string?)format["json_schema"]!["schema"]!["properties"]!["requirements"]!["type"]);
    }

    [Fact]
    public async Task Sends_no_key_to_a_server_that_needs_none()
    {
        await Generate(apiKey: null);

        Assert.Null(Assert.Single(_server.Requests).Authorization);
    }

    [Fact]
    public async Task Records_the_tokens_the_call_used()
    {
        await Generate();

        var usage = _usage.Summarise()!;
        Assert.Equal(("gpt-test", 1, StubOpenAi.InputTokens, StubOpenAi.OutputTokens), (usage.Model, usage.Calls, usage.InputTokens, usage.OutputTokens));
    }

    [Theory]
    [InlineData("""{ "choices": [{ "message": { "content": "Here are the requirements: Docker." } }] }""", "The model's answer was not the JSON that was asked for.")]
    [InlineData("""{ "choices": [{ "message": { "content": "" } }] }""", "The model returned no answer.")]
    [InlineData("""{ "choices": [] }""", "The model returned no answer.")]
    [InlineData("""{ "choices": [{ "message": { "content": null, "refusal": "I can't help with that." } }] }""", "The model declined to answer.")]
    public async Task An_answer_that_cannot_be_used_is_reported_as_unavailable(string body, string expected)
    {
        _server.RawBody = body;

        var error = await Assert.ThrowsAsync<LlmUnavailableException>(() => Generate());

        Assert.Equal(expected, error.Message);
    }

    [Fact]
    public async Task A_refusal_is_reported_with_its_status()
    {
        _server.Refuse = true;

        var error = await Assert.ThrowsAsync<LlmUnavailableException>(() => Generate());

        Assert.Equal("The model refused the request with status 400.", error.Message);
    }

    private Task<Answer> Generate(string? apiKey = "test-key")
    {
        var options = new LlmOptions
        {
            Fallback = new OpenAiCompatibleOptions { BaseUrl = "https://api.example.test/v1/", Model = "gpt-test", ApiKey = apiKey },
        };
        var client = new OpenAiCompatibleClient(new HttpClient(_server), Options.Create(options), _usage, NullLogger<OpenAiCompatibleClient>.Instance);
        return client.GenerateAsync<Answer>(new LlmPrompt("extract", "You are a careful reader.", "The posting.", Schema), CancellationToken.None);
    }
}

public class ChainedLlmClientTests
{
    private static readonly LlmPrompt Prompt = new("match", "System.", "User.", JsonNode.Parse("{}")!);

    private sealed class ScriptedModel(string name, string? answer) : ILlmClient
    {
        public int Calls { get; private set; }

        public string Model => name;

        public Task<T> GenerateAsync<T>(LlmPrompt prompt, CancellationToken ct)
        {
            Calls++;
            return answer is null
                ? throw new LlmUnavailableException($"{name} is down.")
                : Task.FromResult((T)(object)answer);
        }
    }

    [Fact]
    public async Task The_first_model_answers_and_the_rest_are_not_asked()
    {
        var (first, second) = (new ScriptedModel("gemini", "from gemini"), new ScriptedModel("gpt", "from gpt"));
        var chain = Chain(first, second);

        Assert.Equal("from gemini", await chain.GenerateAsync<string>(Prompt, CancellationToken.None));
        Assert.Equal((1, 0), (first.Calls, second.Calls));
        Assert.Equal("gemini", chain.Model);
    }

    [Fact]
    public async Task When_a_model_fails_the_next_one_answers_and_is_named_as_the_engine()
    {
        var chain = Chain(new ScriptedModel("gemini", null), new ScriptedModel("gpt", "from gpt"));

        Assert.Equal("gemini", chain.Model);
        Assert.Equal("from gpt", await chain.GenerateAsync<string>(Prompt, CancellationToken.None));
        Assert.Equal("gpt", chain.Model);
    }

    [Fact]
    public async Task When_every_model_fails_the_last_failure_is_reported()
    {
        var chain = Chain(new ScriptedModel("gemini", null), new ScriptedModel("gpt", null));

        var error = await Assert.ThrowsAsync<LlmUnavailableException>(() => chain.GenerateAsync<string>(Prompt, CancellationToken.None));

        Assert.Equal("gpt is down.", error.Message);
    }

    [Fact]
    public void Usage_names_every_model_that_answered()
    {
        var usage = new LlmUsageRecorder();
        usage.Record("gemini", "match", 10, 2, TimeSpan.FromSeconds(1));
        usage.Record("gpt", "match", 20, 3, TimeSpan.FromSeconds(2));
        usage.Record("gpt", "match", 20, 3, TimeSpan.FromSeconds(2));

        Assert.Equal(new LlmUsage("gemini + gpt", 3, 50, 8, 5000), usage.Summarise());
    }

    private static ChainedLlmClient Chain(params ILlmClient[] models) => new(models, NullLogger<ChainedLlmClient>.Instance);
}
