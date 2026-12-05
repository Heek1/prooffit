using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.GitHub;
using ProofFit.Api.Features.Resumes;
using ProofFit.Api.Features.Vacancies;

namespace ProofFit.Api.Features.Analyses;

/// <param name="GitHubLogin">Optional. A username, "@username" or profile URL whose public code is used as evidence.</param>
public record CreateAnalysisRequest(Guid ResumeId, Guid VacancyId, string? GitHubLogin = null);

/// <summary>An analysis with the two documents it compares, so a report can quote them.</summary>
/// <param name="ExpiresAt">When the comparison and its documents are deleted automatically.</param>
public record AnalysisResponse(
    Guid Id,
    string? GitHubLogin,
    AnalysisStatus Status,
    AnalysisStage Stage,
    string? Engine,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset ExpiresAt,
    bool RequirementsEdited,
    ResumeResponse Resume,
    VacancyResponse Vacancy,
    AnalysisResult? Result,
    InterimResult? Interim)
{
    public static AnalysisResponse From(Analysis analysis, TimeSpan lifetime) => new(
        analysis.Id, analysis.GitHubLogin, analysis.Status, analysis.Stage, analysis.Engine, analysis.Error,
        analysis.CreatedAt, analysis.CompletedAt, analysis.CreatedAt + lifetime, analysis.GivenRequirements is not null,
        ResumeResponse.From(analysis.Resume), VacancyResponse.From(analysis.Vacancy), analysis.Result, analysis.Interim);
}

/// <param name="Interim">The verdicts reached so far, while matching runs.</param>
public record AnalysisProgress(AnalysisStatus Status, AnalysisStage Stage, InterimResult? Interim);

public static class AnalysisEndpoints
{
    private static readonly TimeSpan ProgressPollInterval = TimeSpan.FromMilliseconds(300);

    public static IEndpointRouteBuilder MapAnalysisEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/analyses").WithTags("Analyses");

        group.MapPost("/", Create).RequireRateLimiting(RateLimits.Analyses);
        group.MapGet("/{id:guid}", Get).WithName("GetAnalysis");
        group.MapGet("/{id:guid}/events", Events);
        group.MapDelete("/{id:guid}", Delete);

        return app;
    }

    private static async Task<Results<AcceptedAtRoute<AnalysisResponse>, ValidationProblem>> Create(
        CreateAnalysisRequest request, AppDbContext db, AnalysisQueue queue,
        IOptions<RetentionOptions> retention, CancellationToken ct)
    {
        var resume = await db.Resumes.FindAsync([request.ResumeId], ct);
        var vacancy = await db.Vacancies.FindAsync([request.VacancyId], ct);

        var gitHubLogin = string.IsNullOrWhiteSpace(request.GitHubLogin) ? null : GitHubClient.ParseLogin(request.GitHubLogin);
        var gitHubLoginIsInvalid = gitHubLogin is null && !string.IsNullOrWhiteSpace(request.GitHubLogin);

        if (resume is null || vacancy is null || gitHubLoginIsInvalid)
        {
            var errors = new Dictionary<string, string[]>();
            if (resume is null) errors["resumeId"] = ["There is no resume with this id."];
            if (vacancy is null) errors["vacancyId"] = ["There is no vacancy with this id."];
            if (gitHubLoginIsInvalid) errors["gitHubLogin"] = ["This does not look like a GitHub username."];
            return TypedResults.ValidationProblem(errors);
        }

        var analysis = new Analysis
        {
            Id = Guid.CreateVersion7(),
            Resume = resume,
            Vacancy = vacancy,
            GitHubLogin = gitHubLogin,
            Status = AnalysisStatus.Queued,
            Stage = AnalysisStage.Queued,
            CreatedAt = Timestamp.Now(),
        };
        db.Analyses.Add(analysis);
        await db.SaveChangesAsync(ct);

        // The row is the queue entry; waking the worker only saves it waiting for the
        // next poll. Any instance may be the one that runs it.
        queue.Wake();

        return TypedResults.AcceptedAtRoute(
            AnalysisResponse.From(analysis, retention.Value.Lifetime), "GetAnalysis", new { id = analysis.Id });
    }

    private static async Task<Results<Ok<AnalysisResponse>, NotFound>> Get(
        Guid id, AppDbContext db, IOptions<RetentionOptions> retention, CancellationToken ct)
    {
        var analysis = await db.Analyses
            .AsNoTracking()
            .Include(a => a.Resume)
            .Include(a => a.Vacancy)
            .SingleOrDefaultAsync(a => a.Id == id, ct);

        return analysis is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(AnalysisResponse.From(analysis, retention.Value.Lifetime));
    }

    // Lets someone remove their documents as soon as they have read the report, without
    // waiting for the automatic cleanup.
    private static async Task<Results<NoContent, NotFound>> Delete(Guid id, RetentionCleaner cleaner, CancellationToken ct)
    {
        return await cleaner.DeleteAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<Results<ServerSentEventsResult<AnalysisProgress>, NotFound>> Events(
        Guid id, AppDbContext db, CancellationToken ct)
    {
        if (!await db.Analyses.AnyAsync(a => a.Id == id, ct)) return TypedResults.NotFound();

        return TypedResults.ServerSentEvents(WatchAsync(id, db, ct), eventType: "progress");
    }

    // Emits the current state at once, then every change, and ends with the final state.
    // Progress is read from the database rather than pushed from the worker: it costs a
    // small query a few times a second for the seconds an analysis runs, and in exchange
    // it works unchanged when the API and the worker are separate processes.
    private static async IAsyncEnumerable<AnalysisProgress> WatchAsync(
        Guid id, AppDbContext db, [EnumeratorCancellation] CancellationToken ct)
    {
        AnalysisProgress? last = null;
        while (true)
        {
            var current = await db.Analyses
                .AsNoTracking()
                .Where(a => a.Id == id)
                .Select(a => new AnalysisProgress(a.Status, a.Stage, a.Interim))
                .SingleAsync(ct);

            // A new batch of verdicts is a change worth sending, as is a new stage.
            if (last is null || current.Status != last.Status || current.Stage != last.Stage
                || current.Interim?.Judged.Count != last.Interim?.Judged.Count)
            {
                yield return current;
                last = current;
            }

            if (current.Status is AnalysisStatus.Completed or AnalysisStatus.Failed) yield break;
            await Task.Delay(ProgressPollInterval, ct);
        }
    }
}
