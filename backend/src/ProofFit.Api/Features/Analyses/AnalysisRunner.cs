using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Analyses.Matching;
using ProofFit.Api.Features.GitHub;
using Microsoft.Extensions.Options;
using ProofFit.Api.Features.Llm;

namespace ProofFit.Api.Features.Analyses;

/// <summary>Thrown for a failure the user can act on; its message is shown to them as is.</summary>
public class AnalysisFailedException(string message) : Exception(message);

/// <summary>Carries one analysis from queued to completed or failed.</summary>
/// <param name="extractor">The configured extractor: model-based when a model is set up, keyword otherwise.</param>
/// <param name="matcher">The configured matcher, chosen the same way.</param>
/// <param name="keywordExtractor">Steps in when the model cannot be used.</param>
/// <param name="keywordMatcher">Steps in when the model cannot be used.</param>
public class AnalysisRunner(
    AppDbContext db,
    IRequirementExtractor extractor,
    IRequirementMatcher matcher,
    KeywordRequirementExtractor keywordExtractor,
    KeywordRequirementMatcher keywordMatcher,
    IGitHubEvidenceSource gitHub,
    LlmUsageRecorder llmUsage,
    IOptions<LlmOptions> llmOptions,
    ILogger<AnalysisRunner> logger)
{
    private const string FallbackNote =
        "The language model was unavailable, so this report was produced by keyword matching.";

    public async Task RunAsync(Guid analysisId, CancellationToken ct)
    {
        var analysis = await db.Analyses
            .Include(a => a.Resume)
            .Include(a => a.Vacancy)
            .SingleOrDefaultAsync(a => a.Id == analysisId, ct);

        // Finished analyses can be queued again after a restart; they are left alone.
        if (analysis is null || analysis.Status is AnalysisStatus.Completed or AnalysisStatus.Failed) return;

        using var activity = Telemetry.Source.StartActivity("analysis.run");
        activity?.SetTag("prooffit.analysis.id", analysisId);
        activity?.SetTag("prooffit.analysis.rerun", analysis.GivenRequirements is not null);
        activity?.SetTag("prooffit.analysis.github", analysis.GitHubLogin is not null);
        var started = Stopwatch.GetTimestamp();

        try
        {
            analysis.Status = AnalysisStatus.Running;
            (analysis.Result, analysis.Engine) = await AnalyseAsync(analysis, ct);
            analysis.Status = AnalysisStatus.Completed;
            analysis.Stage = AnalysisStage.Done;
        }
        catch (AnalysisFailedException ex)
        {
            Fail(analysis, ex.Message);
        }
        // Shutdown leaves the analysis as running, and the worker picks it up on next start.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Analysis {AnalysisId} failed", analysisId);
            Fail(analysis, "The analysis failed unexpectedly. Try again.");
        }

        // The report, or the reason it failed, takes the place of the verdicts so far.
        analysis.Interim = null;
        analysis.CompletedAt = Timestamp.Now();
        await db.SaveChangesAsync(ct);

        var outcome = analysis.Status == AnalysisStatus.Completed ? "completed" : "failed";
        var engine = analysis.Engine ?? "none";
        activity?.SetTag("prooffit.analysis.outcome", outcome);
        activity?.SetTag("prooffit.analysis.engine", engine);
        if (analysis.Result is { } result)
        {
            activity?.SetTag("prooffit.analysis.score", result.Score);
            activity?.SetTag("prooffit.analysis.requirements", result.Requirements.Count);
        }
        if (outcome == "failed") activity?.SetStatus(ActivityStatusCode.Error, analysis.Error);

        Telemetry.AnalysesFinished.Add(1, new("outcome", outcome), new("engine", engine));
        Telemetry.AnalysisDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new("outcome", outcome), new("engine", engine));
    }

    private async Task<(AnalysisResult Result, string Engine)> AnalyseAsync(Analysis analysis, CancellationToken ct)
    {
        if (analysis.GivenRequirements is null && await FindEarlierReportAsync(analysis, ct) is { } earlier)
        {
            Activity.Current?.SetTag("prooffit.analysis.reused", true);
            return earlier;
        }

        // A model that is down must not cost the user their report. From the first failed
        // call on, the keyword engine does the rest and the report says so.
        var activeMatcher = matcher;
        string? engineNote = null;

        await EnterStageAsync(analysis, AnalysisStage.ReadingVacancy, ct);
        var vacancy = new NumberedText(analysis.Vacancy.Text);
        IReadOnlyList<ExtractedRequirement> extracted;
        try
        {
            // Requirements the user corrected are taken as they are; the vacancy is not read again.
            extracted = analysis.GivenRequirements is { } given
                ? given.Select(r => new ExtractedRequirement(r.Text, r.Importance, r.VacancyLine)).ToList()
                : await extractor.ExtractAsync(vacancy, ct);
        }
        catch (LlmUnavailableException ex)
        {
            logger.LogWarning(ex, "Model unavailable while reading the vacancy of analysis {AnalysisId}", analysis.Id);
            RecordFallback("extract");
            (activeMatcher, engineNote) = (keywordMatcher, FallbackNote);
            extracted = await keywordExtractor.ExtractAsync(vacancy, ct);
        }

        if (extracted.Count == 0)
        {
            throw new AnalysisFailedException(
                "No requirements were found in the vacancy. Paste the full posting, including its list of requirements.");
        }

        var requirements = extracted
            .Select((r, index) => new Requirement($"R{index + 1}", r.Text, r.Importance, r.VacancyLine))
            .ToList();

        var (evidence, gitHubNote) = await CollectGitHubAsync(analysis, ct);
        var facts = evidence?.Facts ?? [];

        await EnterStageAsync(analysis, AnalysisStage.Matching, ct);
        var resume = new NumberedText(analysis.Resume.Text);
        IReadOnlyList<RequirementMatch> matches;
        try
        {
            matches = await MatchInBatchesAsync(analysis, activeMatcher, requirements, resume, facts, ct);
        }
        catch (LlmUnavailableException ex)
        {
            // The keyword engine is instant, so it judges every requirement again rather than
            // leaving a report half by the model and half by keywords.
            logger.LogWarning(ex, "Model unavailable while matching analysis {AnalysisId}", analysis.Id);
            RecordFallback("match");
            (activeMatcher, engineNote) = (keywordMatcher, FallbackNote);
            matches = EvidenceValidator.Validate(
                requirements, await keywordMatcher.MatchAsync(requirements, resume, facts, ct), resume, facts);
        }
        var result = new AnalysisResult(
            Scoring.Score(matches), matches, evidence, gitHubNote, engineNote, llmUsage.Summarise());
        return (result, activeMatcher.EngineName);
    }

    // The model judges a few requirements per call, and each batch's checked verdicts are saved
    // at once, so the page can show them while the rest are still being judged. The keyword
    // engine is instant and takes them all in one go.
    private async Task<IReadOnlyList<RequirementMatch>> MatchInBatchesAsync(
        Analysis analysis, IRequirementMatcher activeMatcher, IReadOnlyList<Requirement> requirements,
        NumberedText resume, IReadOnlyList<GitHubFact> facts, CancellationToken ct)
    {
        var size = activeMatcher is KeywordRequirementMatcher ? requirements.Count : Math.Max(1, llmOptions.Value.MatchBatchSize);
        var judged = new List<RequirementMatch>(requirements.Count);

        foreach (var batch in requirements.Chunk(size))
        {
            var proposed = await activeMatcher.MatchAsync(batch, resume, facts, ct);
            judged.AddRange(EvidenceValidator.Validate(batch, proposed, resume, facts));
            if (judged.Count == requirements.Count) break;

            analysis.Interim = new InterimResult(
                judged.ToList(),
                requirements.Skip(judged.Count).Select(r => new PendingRequirement(r.Id, r.Text, r.Importance)).ToList());
            await db.SaveChangesAsync(ct);
        }
        return judged;
    }

    // The same resume, vacancy and GitHub login give the same report, so a recent one is
    // handed back instead of being worked out again. That makes a repeated comparison,
    // the sample above all, instant, and it spends none of the daily model quota.
    private async Task<(AnalysisResult Result, string Engine)?> FindEarlierReportAsync(Analysis analysis, CancellationToken ct)
    {
        var candidates = await db.Analyses
            .AsNoTracking()
            .Where(a => a.Id != analysis.Id
                && a.Status == AnalysisStatus.Completed
                && a.Engine == matcher.EngineName
                && a.Resume.Text == analysis.Resume.Text
                && a.Vacancy.Text == analysis.Vacancy.Text
                && a.GivenRequirements == null)
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .ToListAsync(ct);

        // Only a report made in full is worth repeating: not one where the model or GitHub
        // was unavailable, since a fresh attempt may now succeed.
        var earlier = candidates.FirstOrDefault(a =>
            a.Result is { EngineNote: null, GitHubNote: null } &&
            string.Equals(a.GitHubLogin, analysis.GitHubLogin, StringComparison.OrdinalIgnoreCase));

        // The model was not called this time, so the copy claims no usage.
        return earlier is null ? null : (earlier.Result! with { Usage = null }, earlier.Engine!);
    }

    // GitHub is extra evidence, never a precondition: when it cannot be read, the analysis
    // goes ahead on the resume alone and the report says why GitHub is absent.
    private async Task<(GitHubEvidence? Evidence, string? Note)> CollectGitHubAsync(Analysis analysis, CancellationToken ct)
    {
        if (analysis.GitHubLogin is not { } login) return (null, null);

        await EnterStageAsync(analysis, AnalysisStage.CollectingGitHub, ct);
        try
        {
            return (await gitHub.GetAsync(login, ct), null);
        }
        catch (GitHubUnavailableException ex)
        {
            logger.LogWarning(ex, "GitHub evidence for {Login} is unavailable", login);
            return (null, ex.Message);
        }
    }

    private static void RecordFallback(string step)
    {
        Telemetry.ModelFallbacks.Add(1, new KeyValuePair<string, object?>("step", step));
        Activity.Current?.AddEvent(new ActivityEvent("model.fallback", tags: new ActivityTagsCollection { ["step"] = step }));
    }

    // Saved at once so anyone watching the analysis sees the step it is on.
    private async Task EnterStageAsync(Analysis analysis, AnalysisStage stage, CancellationToken ct)
    {
        // A trace shows how long each step took by when the next one began.
        Activity.Current?.AddEvent(new ActivityEvent($"stage.{stage}"));
        analysis.Stage = stage;
        await db.SaveChangesAsync(ct);
    }

    private static void Fail(Analysis analysis, string error)
    {
        analysis.Status = AnalysisStatus.Failed;
        analysis.Error = error;
        analysis.Result = null;
    }
}
