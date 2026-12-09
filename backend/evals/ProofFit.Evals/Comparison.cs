using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ProofFit.Api;

/// <summary>What one case scored, and what its model call took.</summary>
/// <param name="NoAnswer">The model gave no usable answer; every requirement counts as wrong.</param>
record CaseResult(
    string Case, int Right, int Total, int Unsupported, int CitedLines, int RelevantLines,
    int Calls, int InputTokens, int OutputTokens, int DurationMs, bool NoAnswer = false);

/// <summary>
/// The cases one model has finished with one prompt. Kept in a file and added to case by case,
/// so a run the daily quota cut short carries on the next day where it stopped.
/// </summary>
record RunRecord(string Model, string Prompt, List<CaseResult> Cases)
{
    public static RunRecord Load(string path, string model, string prompt)
    {
        if (!File.Exists(path)) return new RunRecord(model, prompt, []);
        var record = JsonSerializer.Deserialize<RunRecord>(File.ReadAllText(path), ApiJson.Options)!;
        if (record.Model != model || record.Prompt != prompt)
            throw new InvalidOperationException($"{path} holds {record.Model} with the {record.Prompt} prompt, not {model} with {prompt}.");
        return record;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Cases.Sort((a, b) => string.CompareOrdinal(a.Case, b.Case));
        File.WriteAllText(path, JsonSerializer.Serialize(this, Indented) + "\n");
    }

    private static readonly JsonSerializerOptions Indented = new(ApiJson.Options) { WriteIndented = true };
}

/// <summary>List prices per million tokens, with where they came from.</summary>
record PriceList(string Source, string Checked, Dictionary<string, TokenPrice> Models);

record TokenPrice(decimal InputPerMillion, decimal OutputPerMillion);

/// <summary>One line of the table: a model with a prompt, over the cases it has finished.</summary>
record ComparisonRow(
    string Model, string Prompt, int Cases, int NoAnswer, int Right, int Total, int Unsupported, int CitedLines, int RelevantLines,
    double InputTokensPerCase, double OutputTokensPerCase, int MedianMs, decimal? CostPerThousandCases)
{
    public double Accuracy => Total == 0 ? 0 : (double)Right / Total;

    public static ComparisonRow From(RunRecord record, PriceList prices)
    {
        // Tokens and time are averaged over the answers; a case with none made no billed call.
        var cases = record.Cases.Where(c => !c.NoAnswer).ToList();
        var count = Math.Max(cases.Count, 1);
        var input = cases.Sum(c => (double)c.InputTokens) / count;
        var output = cases.Sum(c => (double)c.OutputTokens) / count;
        decimal? cost = prices.Models.TryGetValue(record.Model, out var price)
            ? Math.Round(((decimal)input * price.InputPerMillion + (decimal)output * price.OutputPerMillion) / 1000m, 2)
            : null;
        var durations = cases.Select(c => c.DurationMs).Order().ToList();
        var median = durations.Count == 0 ? 0 : durations[durations.Count / 2];
        return new ComparisonRow(
            record.Model, record.Prompt, record.Cases.Count, record.Cases.Count(c => c.NoAnswer),
            record.Cases.Sum(c => c.Right), record.Cases.Sum(c => c.Total), cases.Sum(c => c.Unsupported),
            cases.Sum(c => c.CitedLines), cases.Sum(c => c.RelevantLines),
            input, output, median, cost);
    }
}

/// <summary>Builds the model × prompt table and its chart from the run records.</summary>
static class Comparison
{
    public static IReadOnlyList<ComparisonRow> Rows(IEnumerable<RunRecord> records, PriceList prices, IReadOnlyList<string> promptOrder) =>
        records
            .Where(record => record.Cases.Count > 0)
            .Select(record => ComparisonRow.From(record, prices))
            .OrderBy(row => row.Model == "keyword" ? 1 : 0)
            .ThenBy(row => row.Model, StringComparer.Ordinal)
            .ThenBy(row => Order(promptOrder, row.Prompt))
            .ToList();

    public static string Markdown(IReadOnlyList<ComparisonRow> rows, PriceList prices, int setSize)
    {
        var text = new StringBuilder();
        text.AppendLine("| Model | Prompt | Cases | Accuracy | Unsupported claims | Cited lines that show it | Tokens per case, in / out | Cost per 1,000 analyses | Median time per call |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var row in rows)
        {
            var keyword = row.Model == "keyword";
            var cases = (row.Cases < setSize ? $"{row.Cases} of {setSize} so far" : $"{row.Cases}")
                + (row.NoAnswer > 0 ? $", {row.NoAnswer} with no usable answer" : "");
            var lines = row.CitedLines == 0 ? "none cited" : $"{row.RelevantLines} of {row.CitedLines} ({Percent((double)row.RelevantLines / row.CitedLines)})";
            var tokens = keyword ? "none" : $"{row.InputTokensPerCase:N0} / {row.OutputTokensPerCase:N0}";
            var cost = keyword ? "none"
                : row.CostPerThousandCases is { } c ? (c == 0 ? "$0, runs locally" : $"${c:0.00}")
                : "no price";
            var time = keyword ? "none" : $"{row.MedianMs / 1000.0:0.0} s";
            text.AppendLine($"| `{row.Model}` | {row.Prompt} | {cases} | {row.Right} of {row.Total} ({Percent(row.Accuracy)}) | {row.Unsupported} | {lines} | {tokens} | {cost} | {time} |");
        }
        text.AppendLine();
        text.AppendLine($"Costs use the paid tier's list prices per million tokens, from {prices.Source}, checked {prices.Checked}; " +
            "the free tier these runs used costs nothing. Thinking tokens count as output, as they are billed. " +
            "An analysis here is one case: one resume against its requirements, in one call. " +
            "A case the model gave no usable answer for counts every requirement as wrong; the app would fall back to keywords there.");
        return text.ToString();
    }

    /// <summary>Accuracy as horizontal bars, one group per model, one bar per prompt.</summary>
    public static string Chart(IReadOnlyList<ComparisonRow> rows, IReadOnlyList<string> promptOrder)
    {
        // Blue, orange and green stay apart for the common kinds of colour blindness.
        string[] colours = ["#3a7bd5", "#e08a1e", "#2a9d6f", "#8a8a8a"];
        const int left = 190, barHeight = 18, gap = 4, groupGap = 18, width = 720, plotWidth = 400, top = 44;
        var groups = rows.GroupBy(row => row.Model).ToList();
        var plotBottom = top + groups.Sum(g => g.Count() * (barHeight + gap) - gap + groupGap) - groupGap + 8;
        var height = plotBottom + 28;

        var svg = new StringBuilder();
        svg.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="{width}" height="{height}" font-family="system-ui, -apple-system, Segoe UI, sans-serif" font-size="13" role="img" aria-labelledby="title">""");
        svg.AppendLine("""  <title id="title">Matching accuracy by model and prompt version</title>""");
        svg.AppendLine("""  <rect width="100%" height="100%" fill="#ffffff"/>""");

        var x = left;
        foreach (var (prompt, index) in promptOrder.Select((p, i) => (p, i)))
        {
            svg.AppendLine($"""  <rect x="{x}" y="12" width="12" height="12" rx="2" fill="{colours[index % colours.Length]}"/>""");
            svg.AppendLine($"""  <text x="{x + 18}" y="22" fill="#333">{Escape(prompt)}</text>""");
            x += 34 + prompt.Length * 8;
        }

        for (var tick = 0; tick <= 100; tick += 25)
        {
            var tx = left + plotWidth * tick / 100;
            svg.AppendLine($"""  <line x1="{tx}" y1="{top - 6}" x2="{tx}" y2="{plotBottom}" stroke="#e3e3e3"/>""");
            svg.AppendLine($"""  <text x="{tx}" y="{plotBottom + 18}" fill="#666" text-anchor="middle">{tick}%</text>""");
        }

        var y = top;
        foreach (var group in groups)
        {
            var groupHeight = group.Count() * (barHeight + gap) - gap;
            svg.AppendLine($"""  <text x="{left - 10}" y="{y + groupHeight / 2 + 5}" fill="#222" text-anchor="end" font-weight="600">{Escape(group.Key)}</text>""");
            foreach (var row in group)
            {
                var colour = colours[Math.Max(Order(promptOrder, row.Prompt), 0) % colours.Length];
                if (row.Model == "keyword") colour = colours[^1];
                var barWidth = (int)Math.Round(plotWidth * row.Accuracy);
                var label = Percent(row.Accuracy) + (row.Unsupported > 0 ? $", {row.Unsupported} unsupported" : "");
                svg.AppendLine($"""  <rect x="{left}" y="{y}" width="{barWidth}" height="{barHeight}" rx="2" fill="{colour}"><title>{Escape($"{row.Model}, {row.Prompt}: {row.Right} of {row.Total}")}</title></rect>""");
                svg.AppendLine($"""  <text x="{left + barWidth + 6}" y="{y + 13}" fill="#333">{Escape(label)}</text>""");
                y += barHeight + gap;
            }
            y += groupGap - gap;
        }

        svg.AppendLine("</svg>");
        return svg.ToString();
    }

    private static int Order(IReadOnlyList<string> promptOrder, string prompt)
    {
        for (var i = 0; i < promptOrder.Count; i++)
            if (promptOrder[i] == prompt) return i;
        return promptOrder.Count;
    }

    private static string Percent(double value) => value.ToString("P1", CultureInfo.InvariantCulture).Replace(" ", "");

    private static string Escape(string text) => WebUtility.HtmlEncode(text);
}
