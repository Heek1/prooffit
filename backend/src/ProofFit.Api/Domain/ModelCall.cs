namespace ProofFit.Api.Domain;

/// <summary>
/// One call to a language model, kept to show what the model engine costs and how reliable
/// each provider is. It holds no part of any document and is not linked to a comparison, so
/// it outlives the comparisons themselves.
/// </summary>
public class ModelCall
{
    public Guid Id { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>The model asked, such as gemini-3.5-flash.</summary>
    public string Model { get; set; } = "";

    /// <summary>What the call was for: "extract" (requirements from a vacancy) or "match".</summary>
    public string Purpose { get; set; } = "";

    /// <summary>False when no usable answer came back: a refusal, a timeout, or JSON that could not be read.</summary>
    public bool Succeeded { get; set; }

    /// <summary>True when an earlier model failed the same request and this one was asked instead.</summary>
    public bool FellBack { get; set; }

    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public int DurationMs { get; set; }
}
