using System.Text.Json.Nodes;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Usage;

namespace ProofFit.Api.Features.Llm;

public class LlmOptions
{
    /// <summary>A Gemini API key. Empty leaves Gemini out.</summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "gemini-3.5-flash";

    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/";

    /// <summary>
    /// How many requirements the model judges in one call. Smaller batches let the report fill in
    /// sooner, at the price of more calls, each of which repeats the resume.
    /// </summary>
    public int MatchBatchSize { get; set; } = 5;

    /// <summary>A second provider, asked when Gemini gives no usable answer, or alone when Gemini has no key.</summary>
    public OpenAiCompatibleOptions Fallback { get; set; } = new();

    public bool UsesGemini => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>False means no model is configured and analyses use the keyword engine.</summary>
    public bool IsConfigured => UsesGemini || Fallback.IsConfigured;
}

/// <summary>
/// Any provider that speaks OpenAI's chat completions API with JSON Schema output: OpenAI
/// itself, a local Ollama, or a hosted gateway.
/// </summary>
public class OpenAiCompatibleOptions
{
    /// <summary>The API's root, ending in a slash: "https://api.openai.com/v1/" or "http://localhost:11434/v1/".</summary>
    public string? BaseUrl { get; set; }

    public string? Model { get; set; }

    /// <summary>Sent as a bearer token. A local server may need none.</summary>
    public string? ApiKey { get; set; }

    /// <summary>The provider's name in traces, after OpenTelemetry's conventions: "openai", "ollama".</summary>
    public string Provider { get; set; } = "openai";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Model);
}

/// <summary>
/// The model could not produce a usable answer: it was unreachable, refused, or returned
/// something that is not the JSON asked for. Callers fall back to the keyword engine.
/// </summary>
public class LlmUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The model answered, but with nothing usable: empty, not the JSON asked for, or about none
/// of the requirements. Unlike a refusal or an outage, this says something about the model.
/// </summary>
public class LlmAnswerException(string message, Exception? inner = null) : LlmUnavailableException(message, inner);

/// <param name="Purpose">What the call is for, used in logs: "extract" or "match".</param>
/// <param name="Schema">A JSON Schema the answer must follow.</param>
public record LlmPrompt(string Purpose, string System, string User, JsonNode Schema);

/// <summary>
/// A language model that answers with JSON of a given shape. The interface is all the
/// extractor and matcher know about a provider, so adding one means one new class.
/// </summary>
public interface ILlmClient
{
    string Model { get; }

    /// <exception cref="LlmUnavailableException">No usable answer came back.</exception>
    Task<T> GenerateAsync<T>(LlmPrompt prompt, CancellationToken ct);
}

/// <summary>
/// Adds up the model calls made while one analysis runs, so its report can say what it
/// cost, and passes each call, failed ones included, to the log of all calls when there is
/// one. One instance per analysis (scoped).
/// </summary>
public class LlmUsageRecorder(ModelCallLog? log = null)
{
    private readonly List<string> _models = [];
    private int _calls, _inputTokens, _outputTokens;
    private TimeSpan _duration;

    // The purpose of the last call that failed. The next call for the same purpose is a
    // fallback: the chain asking the next model, within this one analysis.
    private string? _failedPurpose;

    public void Record(string model, string purpose, int inputTokens, int outputTokens, TimeSpan duration)
    {
        if (!_models.Contains(model)) _models.Add(model);
        _calls++;
        _inputTokens += inputTokens;
        _outputTokens += outputTokens;
        _duration += duration;
        Log(model, purpose, succeeded: true, inputTokens, outputTokens, duration);
    }

    /// <summary>A call that gave no usable answer. It costs no tokens the report counts, but it took time.</summary>
    public void RecordFailure(string model, string purpose, TimeSpan duration) =>
        Log(model, purpose, succeeded: false, 0, 0, duration);

    private void Log(string model, string purpose, bool succeeded, int inputTokens, int outputTokens, TimeSpan duration)
    {
        var fellBack = _failedPurpose == purpose;
        _failedPurpose = succeeded ? null : purpose;
        log?.Add(new ModelCall
        {
            Id = Guid.CreateVersion7(),
            At = Timestamp.Now(),
            Model = model,
            Purpose = purpose,
            Succeeded = succeeded,
            FellBack = fellBack,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            DurationMs = (int)duration.TotalMilliseconds,
        });
    }

    /// <summary>Null when the analysis made no model calls. Models are listed in the order they answered.</summary>
    public LlmUsage? Summarise() => _models.Count == 0
        ? null
        : new LlmUsage(string.Join(" + ", _models), _calls, _inputTokens, _outputTokens, (int)_duration.TotalMilliseconds);
}
