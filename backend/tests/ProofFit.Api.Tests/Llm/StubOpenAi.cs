using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProofFit.Api.Tests.Llm;

/// <summary>
/// Stands in for an API that speaks OpenAI's chat completions: OpenAI itself, Ollama or a
/// gateway. Each answer is the JSON the model would have written, wrapped in the response
/// envelope with a fixed token count.
/// </summary>
public sealed class StubOpenAi : HttpMessageHandler
{
    public const int InputTokens = 300;
    public const int OutputTokens = 40;

    public string ExtractAnswer { get; set; } = """{ "requirements": [] }""";

    public string MatchAnswer { get; set; } = """{ "matches": [] }""";

    /// <summary>When set, every call is refused the way a server refuses an exhausted quota.</summary>
    public bool Refuse { get; set; }

    /// <summary>When set, replaces the whole response body, envelope included.</summary>
    public string? RawBody { get; set; }

    public ConcurrentQueue<(string Url, string? Authorization, JsonNode Body)> Requests { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!;
        Requests.Enqueue((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));

        // 400 rather than 429, so the client's retry policy does not wait between attempts.
        if (Refuse)
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("""{ "error": { "message": "Quota exceeded." } }""") };

        // The prompts are told apart by the name of the schema they ask for.
        var isExtract = (string?)body["response_format"]!["json_schema"]!["name"] == "extract";
        var envelope = RawBody ?? JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { role = "assistant", content = isExtract ? ExtractAnswer : MatchAnswer } } },
            usage = new { prompt_tokens = InputTokens, completion_tokens = OutputTokens },
        });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(envelope) };
    }
}
