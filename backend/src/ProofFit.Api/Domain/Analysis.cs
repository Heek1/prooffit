namespace ProofFit.Api.Domain;

public enum AnalysisStatus { Queued, Running, Completed, Failed }

/// <summary>The step a running analysis is on, shown to the user as progress.</summary>
public enum AnalysisStage { Queued, ReadingVacancy, CollectingGitHub, Matching, Done }

public enum Importance { MustHave, NiceToHave }

public enum MatchStatus { Missing, Partial, Confirmed }

/// <summary>One comparison of a resume with a vacancy.</summary>
public class Analysis
{
    public Guid Id { get; set; }

    public Guid ResumeId { get; set; }
    public Resume Resume { get; set; } = null!;

    public Guid VacancyId { get; set; }
    public Vacancy Vacancy { get; set; } = null!;

    /// <summary>The candidate's GitHub login, when they want their public code used as evidence.</summary>
    public string? GitHubLogin { get; set; }

    /// <summary>Requirements the user set when comparing again. Null when they are read from the vacancy.</summary>
    public List<GivenRequirement>? GivenRequirements { get; set; }

    public AnalysisStatus Status { get; set; }
    public AnalysisStage Stage { get; set; }

    /// <summary>Which matcher produced the result, such as "keyword".</summary>
    public string? Engine { get; set; }

    /// <summary>Why the analysis failed, worded for the user. Null unless it failed.</summary>
    public string? Error { get; set; }

    /// <summary>Null until the analysis completes.</summary>
    public AnalysisResult? Result { get; set; }

    /// <summary>
    /// The verdicts reached so far while the requirements are being matched, so the page can show
    /// them as they come. Null before matching starts and once the analysis has ended.
    /// </summary>
    public InterimResult? Interim { get; set; }

    /// <summary>Until when a worker holds this analysis. Another worker may take it over once this has passed.</summary>
    public DateTimeOffset? LeaseExpiresAt { get; set; }

    /// <summary>How many times a worker has taken this analysis on.</summary>
    public int Attempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>
/// The finished report. Stored as one JSON document: it is written once and always read
/// whole, so separate tables for requirements and evidence would add joins and no queries.
/// </summary>
/// <param name="GitHub">What the candidate's public code showed. Null when no login was given or GitHub could not be read.</param>
/// <param name="GitHubNote">Why GitHub evidence is absent although a login was given, worded for the user.</param>
/// <param name="EngineNote">Set when the configured model could not be used and the keyword engine stepped in.</param>
/// <param name="Usage">What the model calls for this analysis cost. Null when no model was called.</param>
public record AnalysisResult(
    int Score,
    IReadOnlyList<RequirementMatch> Requirements,
    GitHubEvidence? GitHub,
    string? GitHubNote,
    string? EngineNote,
    LlmUsage? Usage);

/// <summary>Where matching has got to: the requirements judged so far, checked, and those still waiting.</summary>
public record InterimResult(IReadOnlyList<RequirementMatch> Judged, IReadOnlyList<PendingRequirement> Pending);

/// <summary>A requirement read from the vacancy that has no verdict yet.</summary>
public record PendingRequirement(string Id, string Text, Importance Importance);

/// <summary>A requirement the user wrote or corrected, judged as given instead of read from the vacancy.</summary>
public record GivenRequirement(string Text, Importance Importance, int? VacancyLine);

public record LlmUsage(string Model, int Calls, int InputTokens, int OutputTokens, int DurationMs);

/// <summary>A requirement from the vacancy and the verdict on it.</summary>
/// <param name="Id">Stable within one analysis: "R1", "R2", and so on.</param>
/// <param name="VacancyLine">1-based line of the vacancy the requirement came from, when known.</param>
/// <param name="ResumeLines">1-based resume lines that support the verdict.</param>
/// <param name="GitHubFacts">Ids of the GitHub facts that support the verdict.</param>
/// <param name="Quotes">
/// The words of the cited resume lines that show the requirement, exactly as they stand in the
/// line, so the report can mark them. Empty for the keyword engine and for reports made before
/// quotes were checked.
/// </param>
public record RequirementMatch(
    string Id,
    string Text,
    Importance Importance,
    int? VacancyLine,
    MatchStatus Status,
    string Reason,
    IReadOnlyList<int> ResumeLines,
    IReadOnlyList<string> GitHubFacts,
    IReadOnlyList<ResumeQuote>? Quotes = null);

/// <summary>Words copied from one resume line as evidence.</summary>
/// <param name="Line">The 1-based resume line the words are in.</param>
/// <param name="Text">The words, exactly as they appear in that line.</param>
public record ResumeQuote(int Line, string Text);
