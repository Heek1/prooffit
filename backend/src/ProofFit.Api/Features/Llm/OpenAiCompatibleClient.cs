using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace ProofFit.Api.Features.Llm;

/// <summary>
/// Calls a provider through OpenAI's chat completions API, asking for JSON that follows a
/// schema. The same class talks to OpenAI, a local Ollama and the hosted gateways that copy
/// the API; only the address, model and key differ.
/// </summary>
public class OpenAiCompatibleClient(
    HttpClient http, IOptions<LlmOptions> options, LlmUsageRecorder usage, ILogger<OpenAiCompatibleClient> logger) : ILlmClient
{
    private OpenAiCompatibleOptions Settings => options.Value.Fallback;

    public string Model => Settings.Model ?? "";

    public async Task<T> GenerateAsync<T>(LlmPrompt prompt, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            return await AskAsync<T>(prompt, ct);
        }
        catch (LlmUnavailableException)
        {
            usage.RecordFailure(Model, prompt.Purpose, Stopwatch.GetElapsedTime(started));
            throw;
        }
    }

    private async Task<T> AskAsync<T>(LlmPrompt prompt, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Settings.BaseUrl}chat/completions")
        {
            Content = JsonContent.Create(new
            {
                model = Model,
                // The same documents should get the same verdicts.
                temperature = 0,
                messages = new[]
                {
                    new { role = "system", content = prompt.System },
                    new { role = "user", content = prompt.User },
                },
                // Not strict: strict mode demands every property be required and no others
                // allowed, which the prompts' schemas do not promise. The answer is checked
                // against the documents afterwards in any case.
                response_format = new
                {
                    type = "json_schema",
                    json_schema = new { name = prompt.Purpose, schema = prompt.Schema, strict = false },
                },
            }),
        };
        if (!string.IsNullOrWhiteSpace(Settings.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.ApiKey);

        using var activity = Telemetry.Source.StartActivity($"chat {Model}", ActivityKind.Client);
        activity?.SetTag("gen_ai.operation.name", "chat");
        activity?.SetTag("gen_ai.provider.name", Settings.Provider);
        activity?.SetTag("gen_ai.request.model", Model);
        activity?.SetTag("prooffit.prompt", prompt.Purpose);

        var started = Stopwatch.GetTimestamp();
        CompletionResponse? response;
        try
        {
            using var reply = await http.SendAsync(request, ct);
            if (!reply.IsSuccessStatusCode)
            {
                // The body explains the refusal. It goes to the log for the operator and is
                // never shown to the user.
                logger.LogWarning("{Provider} refused the {Purpose} call with {Status}: {Body}",
                    Settings.Provider, prompt.Purpose, (int)reply.StatusCode, await reply.Content.ReadAsStringAsync(ct));
                throw new LlmUnavailableException($"The model refused the request with status {(int)reply.StatusCode}.");
            }
            response = await reply.Content.ReadFromJsonAsync<CompletionResponse>(ct);
        }
        catch (Exception ex) when (ex is not LlmUnavailableException && !ct.IsCancellationRequested)
        {
            throw new LlmUnavailableException("The model could not be reached.", ex);
        }

        var (inputTokens, outputTokens) = (response?.Usage?.PromptTokens ?? 0, response?.Usage?.CompletionTokens ?? 0);
        usage.Record(Model, prompt.Purpose, inputTokens, outputTokens, Stopwatch.GetElapsedTime(started));
        activity?.SetTag("gen_ai.usage.input_tokens", inputTokens);
        activity?.SetTag("gen_ai.usage.output_tokens", outputTokens);
        Telemetry.ModelTokens.Add(inputTokens, new("gen_ai.token.type", "input"), new("gen_ai.request.model", Model));
        Telemetry.ModelTokens.Add(outputTokens, new("gen_ai.token.type", "output"), new("gen_ai.request.model", Model));

        var message = response?.Choices?.FirstOrDefault()?.Message;
        if (!string.IsNullOrWhiteSpace(message?.Refusal))
            throw new LlmUnavailableException("The model declined to answer.");
        if (string.IsNullOrWhiteSpace(message?.Content))
            throw new LlmUnavailableException("The model returned no answer.");

        try
        {
            return JsonSerializer.Deserialize<T>(message.Content, ApiJson.Options)
                ?? throw new LlmUnavailableException("The model returned an empty answer.");
        }
        catch (JsonException ex)
        {
            throw new LlmUnavailableException("The model's answer was not the JSON that was asked for.", ex);
        }
    }

    private record CompletionResponse(List<Choice>? Choices, Usage? Usage);

    private record Choice(Message? Message);

    private record Message(string? Content, string? Refusal);

    private record Usage(
        [property: JsonPropertyName("prompt_tokens")] int PromptTokens,
        [property: JsonPropertyName("completion_tokens")] int CompletionTokens);
}
