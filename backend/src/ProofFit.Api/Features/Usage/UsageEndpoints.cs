using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Usage;

public class UsageOptions
{
    /// <summary>How long model call records are kept.</summary>
    public TimeSpan Keep { get; set; } = TimeSpan.FromDays(30);

    /// <summary>
    /// Prices per million tokens, by model name, for an estimate of what the calls cost. A model
    /// without a price (a free tier, a local model) shows no estimate rather than a guess.
    /// </summary>
    public Dictionary<string, ModelPrice> Prices { get; set; } = [];
}

public class ModelPrice
{
    public decimal InputPerMillion { get; set; }
    public decimal OutputPerMillion { get; set; }
}

/// <param name="EstimatedCost">In US dollars; null when any model in the figures has no price set.</param>
public record UsageSummary(
    int Days,
    UsageFigures Total,
    IReadOnlyList<ModelUsage> Models,
    IReadOnlyList<PurposeUsage> Purposes,
    IReadOnlyList<DayUsage> ByDay);

/// <param name="Failed">Calls with no usable answer.</param>
/// <param name="FellBack">Calls made because an earlier model failed the same request.</param>
/// <param name="MedianMs">Median time of a call, failed ones included.</param>
/// <param name="EstimatedCost">In US dollars; null when a model in these figures has no price set.</param>
public record UsageFigures(
    int Calls, int Failed, int FellBack, long InputTokens, long OutputTokens, int MedianMs, int P95Ms, decimal? EstimatedCost);

public record ModelUsage(string Model, UsageFigures Figures);

public record PurposeUsage(string Purpose, UsageFigures Figures);

public record DayUsage(DateOnly Date, int Calls, int Failed);

public static class UsageEndpoints
{
    public const int MaxDays = 30;

    public static IEndpointRouteBuilder MapUsageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/usage", Summary).WithTags("Usage");
        return app;
    }

    // Open to anyone, like the reports: it holds counts and timings, nothing from a document.
    private static async Task<Results<Ok<UsageSummary>, ValidationProblem>> Summary(
        AppDbContext db, IOptions<UsageOptions> options, CancellationToken ct, int days = 7)
    {
        if (days is < 1 or > MaxDays)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["days"] = [$"Choose between 1 and {MaxDays} days."],
            });
        }

        var since = Timestamp.Now().AddDays(-days);
        var calls = await db.ModelCalls.AsNoTracking().Where(c => c.At >= since).ToListAsync(ct);
        return TypedResults.Ok(Summarise(days, calls, options.Value.Prices));
    }

    public static UsageSummary Summarise(int days, IReadOnlyList<ModelCall> calls, IReadOnlyDictionary<string, ModelPrice> prices) =>
        new(
            days,
            Figures(calls, prices),
            calls.GroupBy(c => c.Model).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new ModelUsage(g.Key, Figures(g.ToList(), prices))).ToList(),
            calls.GroupBy(c => c.Purpose).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new PurposeUsage(g.Key, Figures(g.ToList(), prices))).ToList(),
            calls.GroupBy(c => DateOnly.FromDateTime(c.At.UtcDateTime)).OrderBy(g => g.Key)
                .Select(g => new DayUsage(g.Key, g.Count(), g.Count(c => !c.Succeeded))).ToList());

    private static UsageFigures Figures(IReadOnlyList<ModelCall> calls, IReadOnlyDictionary<string, ModelPrice> prices)
    {
        var durations = calls.Select(c => c.DurationMs).Order().ToList();
        decimal? cost = 0m;
        foreach (var call in calls)
        {
            if (!prices.TryGetValue(call.Model, out var price)) { cost = null; break; }
            cost += (call.InputTokens * price.InputPerMillion + call.OutputTokens * price.OutputPerMillion) / 1_000_000m;
        }

        return new UsageFigures(
            calls.Count,
            calls.Count(c => !c.Succeeded),
            calls.Count(c => c.FellBack),
            calls.Sum(c => (long)c.InputTokens),
            calls.Sum(c => (long)c.OutputTokens),
            Percentile(durations, 0.5),
            Percentile(durations, 0.95),
            cost is { } total ? Math.Round(total, 4) : null);
    }

    // Nearest-rank percentile: the smallest value with at least that share of calls at or below it.
    private static int Percentile(IReadOnlyList<int> sorted, double share) =>
        sorted.Count == 0 ? 0 : sorted[Math.Max(0, (int)Math.Ceiling(share * sorted.Count) - 1)];
}
