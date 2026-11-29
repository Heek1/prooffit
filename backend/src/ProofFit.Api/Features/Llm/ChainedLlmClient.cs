namespace ProofFit.Api.Features.Llm;

/// <summary>
/// Asks each configured model in turn until one gives a usable answer. Only when all of
/// them fail does the caller see the failure, and fall back to the keyword engine.
/// </summary>
public class ChainedLlmClient(IReadOnlyList<ILlmClient> models, ILogger<ChainedLlmClient> logger) : ILlmClient
{
    private ILlmClient? _answered;

    /// <summary>The model that gave the last answer; before any, the first one asked.</summary>
    public string Model => (_answered ?? models[0]).Model;

    public async Task<T> GenerateAsync<T>(LlmPrompt prompt, CancellationToken ct)
    {
        LlmUnavailableException? last = null;
        for (var index = 0; index < models.Count; index++)
        {
            var model = models[index];
            try
            {
                var answer = await model.GenerateAsync<T>(prompt, ct);
                _answered = model;
                return answer;
            }
            catch (LlmUnavailableException ex)
            {
                last = ex;
                if (index + 1 < models.Count)
                {
                    logger.LogWarning(ex, "{Model} gave no usable {Purpose} answer; asking {Next}",
                        model.Model, prompt.Purpose, models[index + 1].Model);
                    Telemetry.ProviderFallbacks.Add(1,
                        new KeyValuePair<string, object?>("from", model.Model),
                        new KeyValuePair<string, object?>("to", models[index + 1].Model));
                }
            }
        }

        throw last ?? new LlmUnavailableException("No model is configured.");
    }
}
