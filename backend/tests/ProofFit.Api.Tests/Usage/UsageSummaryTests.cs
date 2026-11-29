using ProofFit.Api.Domain;
using ProofFit.Api.Features.Usage;

namespace ProofFit.Api.Tests.Usage;

public class UsageSummaryTests
{
    private static readonly DateTimeOffset Monday = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private static ModelCall Call(string model, int ms, bool ok = true, bool fellBack = false, string purpose = "match",
        int input = 1000, int output = 100, int day = 0) => new()
    {
        Model = model, Purpose = purpose, Succeeded = ok, FellBack = fellBack, DurationMs = ms,
        InputTokens = ok ? input : 0, OutputTokens = ok ? output : 0, At = Monday.AddDays(day),
    };

    [Fact]
    public void Adds_up_calls_failures_fallbacks_and_tokens_by_model_purpose_and_day()
    {
        ModelCall[] calls =
        [
            Call("gemini", 900, ok: false),
            Call("gpt", 1200, fellBack: true),
            Call("gemini", 800, purpose: "extract", day: 1),
            Call("gemini", 1000, day: 1),
        ];

        var summary = UsageEndpoints.Summarise(7, calls, new Dictionary<string, ModelPrice>());

        Assert.Equal((4, 1, 1, 3000L, 300L), (summary.Total.Calls, summary.Total.Failed, summary.Total.FellBack, summary.Total.InputTokens, summary.Total.OutputTokens));
        Assert.Equal(["gemini", "gpt"], summary.Models.Select(m => m.Model));
        Assert.Equal((3, 1), (summary.Models[0].Figures.Calls, summary.Models[0].Figures.Failed));
        Assert.Equal(["extract", "match"], summary.Purposes.Select(p => p.Purpose));
        Assert.Equal(
            [new DayUsage(new DateOnly(2026, 11, 23), 2, 1), new DayUsage(new DateOnly(2026, 11, 24), 2, 0)],
            summary.ByDay);
    }

    [Fact]
    public void Gives_the_median_and_95th_percentile_of_call_times()
    {
        var calls = Enumerable.Range(1, 20).Select(i => Call("gemini", i * 100)).ToList();

        var figures = UsageEndpoints.Summarise(7, calls, new Dictionary<string, ModelPrice>()).Total;

        Assert.Equal((1000, 1900), (figures.MedianMs, figures.P95Ms));
    }

    [Fact]
    public void Estimates_cost_only_when_every_model_has_a_price()
    {
        var prices = new Dictionary<string, ModelPrice> { ["gpt"] = new() { InputPerMillion = 2.5m, OutputPerMillion = 10m } };

        var priced = UsageEndpoints.Summarise(7, [Call("gpt", 1, input: 1_000_000, output: 100_000)], prices);
        var mixed = UsageEndpoints.Summarise(7, [Call("gpt", 1), Call("gemini", 1)], prices);

        Assert.Equal(3.5m, priced.Total.EstimatedCost);
        Assert.Null(mixed.Total.EstimatedCost);
        Assert.NotNull(mixed.Models.Single(m => m.Model == "gpt").Figures.EstimatedCost);
    }

    [Fact]
    public void Reports_nothing_for_a_window_without_calls()
    {
        var summary = UsageEndpoints.Summarise(7, [], new Dictionary<string, ModelPrice>());

        Assert.Equal(new UsageFigures(0, 0, 0, 0, 0, 0, 0, 0m), summary.Total);
        Assert.Empty(summary.Models);
    }
}
