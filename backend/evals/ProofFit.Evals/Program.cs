// Measures a matcher against hand-labelled cases.
//
//   dotnet run --project evals/ProofFit.Evals                          keyword engine
//   dotnet run --project evals/ProofFit.Evals -- --engine model        model engine (needs LLM_API_KEY)
//     with LLM_BASE_URL and LLM_MODEL set, the model is any API that speaks OpenAI's chat
//     completions, such as a local Ollama at http://localhost:11434/v1
//   dotnet run --project evals/ProofFit.Evals -- --min-accuracy 0.6    fail when accuracy drops below 60%
//   dotnet run --project evals/ProofFit.Evals -- --from 10             start at the case file named 10-...
//   dotnet run --project evals/ProofFit.Evals -- --only 05,13,21       run only the case files named 05-..., 13-... and 21-...
//   dotnet run --project evals/ProofFit.Evals -- --show-misses        list every wrong verdict with its reason
//   dotnet run --project evals/ProofFit.Evals -- --markdown out.md     also write the figures as a markdown summary
//   dotnet run --project evals/ProofFit.Evals -- --suite extraction    measure reading requirements from vacancies
//   ... --suite extraction --min-recall 0.7 --min-precision 0.8        fail below these
//   ... --engine model --prompt minimal                                 judge with another version of the prompt
//   ... --record evals/results/x.json                                   keep each case's figures in x.json, skip those
//                                                                       already there, so a run can resume another day
//   dotnet run --project evals/ProofFit.Evals -- --suite comparison     the model × prompt table and chart from those files
//
// A model on a free tier allows only a few calls a day, one per case here. When it stops
// answering, the run ends with the cases it finished and says where to resume.
//
// Each case gives a resume, optional GitHub facts, and requirements labelled with the
// verdict a careful human reviewer would reach. Requirements are given rather than
// extracted, so the numbers measure matching alone.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProofFit.Api;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Analyses.Matching;
using ProofFit.Api.Features.Llm;

// Numbers print the same on every machine, whatever its regional settings.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var engine = Option("--engine") ?? "keyword";
var minAccuracy = double.Parse(Option("--min-accuracy") ?? "0", CultureInfo.InvariantCulture);
var from = Option("--from");
var only = Option("--only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var showMisses = args.Contains("--show-misses");
var suite = Option("--suite") ?? "matching";
var recordPath = Option("--record");

if (suite == "comparison") return WriteComparison();

var prompt = MatchPrompts.Current;
if (Option("--prompt") is { } version)
{
    if (MatchPrompts.Find(version) is not { } chosen)
    {
        Console.Error.WriteLine($"Unknown prompt '{version}'. Use {string.Join(", ", MatchPrompts.All.Select(p => p.Version))}.");
        return 2;
    }
    prompt = chosen;
}

// Every call the model makes is counted here, so each case's tokens and time can be recorded.
var usage = new LlmUsageRecorder();

ILlmClient? llm = null;
IRequirementMatcher matcher;
switch (engine)
{
    case "keyword":
        matcher = new KeywordRequirementMatcher();
        break;
    case "model":
        var apiKey = Environment.GetEnvironmentVariable("LLM_API_KEY");
        var model = Environment.GetEnvironmentVariable("LLM_MODEL");
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // LLM_BASE_URL points at any API that speaks OpenAI's chat completions (OpenAI, a
        // local Ollama); without it the model is Gemini.
        if (Environment.GetEnvironmentVariable("LLM_BASE_URL") is { Length: > 0 } baseUrl)
        {
            if (string.IsNullOrWhiteSpace(model))
            {
                Console.Error.WriteLine("Set LLM_MODEL to the model to ask at LLM_BASE_URL.");
                return 2;
            }
            var fallback = new OpenAiCompatibleOptions { BaseUrl = baseUrl.TrimEnd('/') + "/", Model = model, ApiKey = apiKey };
            llm = new OpenAiCompatibleClient(http, Options.Create(new LlmOptions { Fallback = fallback }), usage, NullLogger<OpenAiCompatibleClient>.Instance);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                Console.Error.WriteLine("Set LLM_API_KEY to evaluate the model engine.");
                return 2;
            }
            var options = new LlmOptions { ApiKey = apiKey };
            if (!string.IsNullOrWhiteSpace(model)) options.Model = model;
            llm = new GeminiClient(http, Options.Create(options), usage, NullLogger<GeminiClient>.Instance);
        }
        matcher = new LlmRequirementMatcher(llm, prompt: prompt);
        break;
    default:
        Console.Error.WriteLine($"Unknown engine '{engine}'. Use keyword or model.");
        return 2;
}

if (suite == "extraction") return await EvaluateExtractionAsync();
if (suite != "matching")
{
    Console.Error.WriteLine($"Unknown suite '{suite}'. Use matching or extraction.");
    return 2;
}

var cases = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "cases"), "*.json")
    .Order(StringComparer.Ordinal)
    .Where(path => from is null || string.CompareOrdinal(Path.GetFileName(path), from) >= 0)
    .Where(path => only is null || only.Any(prefix => Path.GetFileName(path).StartsWith(prefix + "-", StringComparison.Ordinal)))
    .Select(path => (File: Path.GetFileNameWithoutExtension(path), Case: JsonSerializer.Deserialize<EvalCase>(File.ReadAllText(path), ApiJson.Options)!))
    .ToList();
string? stoppedAt = null;

var statuses = new[] { MatchStatus.Confirmed, MatchStatus.Partial, MatchStatus.Missing };
var tally = new Tally(statuses);
// The same answers judged by the validator as it was before it checked quotes: every line
// number that exists counts, whatever the quote. Shows what the quote check itself changes.
var unquoted = new Tally(statuses);
var quoting = false;
var perCase = new List<(string Name, string Result)>();
var promptName = llm is null ? "none" : prompt.Version;
RunRecord? record = null;
try
{
    if (recordPath is not null) record = RunRecord.Load(recordPath, matcher.EngineName, promptName);
}
catch (InvalidOperationException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

Console.WriteLine($"Engine: {matcher.EngineName}");
if (llm is not null) Console.WriteLine($"Prompt: {prompt.Version}");
if (record is { Cases.Count: > 0 }) Console.WriteLine($"Already recorded: {record.Cases.Count} cases, which are skipped");
Console.WriteLine();
Console.WriteLine($"{"Case",-30} Correct");

foreach (var (caseFile, evalCase) in cases)
{
    if (record is not null && record.Cases.Any(done => done.Case == caseFile)) continue;
    var requirements = evalCase.Requirements
        .Select((r, index) => new Requirement($"R{index + 1}", r.Text, r.Importance, null))
        .ToList();
    var resume = new NumberedText(string.Join('\n', evalCase.Resume));
    var facts = evalCase.GitHubFacts ?? [];

    // The same path an analysis takes: the matcher proposes, the validator decides.
    IReadOnlyList<ProposedMatch> proposed;
    var before = usage.Summarise();
    try
    {
        proposed = await WithRetriesAsync(() => matcher.MatchAsync(requirements, resume, facts, CancellationToken.None));
    }
    catch (LlmAnswerException ex)
    {
        // The model answered with nothing usable. The app would fall back to keywords; here
        // every requirement of the case counts as wrong, so a model that often fails shows it.
        tally.AddUnanswered(requirements.Count);
        Console.WriteLine($"{evalCase.Name,-30} no usable answer: {ex.Message}");
        perCase.Add((evalCase.Name, $"no usable answer: {ex.Message}"));
        if (record is not null)
        {
            record.Cases.Add(new CaseResult(caseFile, 0, requirements.Count, 0, 0, 0, 0, 0, 0, 0, NoAnswer: true));
            record.Save(recordPath!);
        }
        continue;
    }
    catch (LlmUnavailableException ex)
    {
        stoppedAt = caseFile;
        Console.WriteLine($"{evalCase.Name,-30} not run: {ex.Message}");
        perCase.Add((evalCase.Name, $"not run: {ex.Message}"));
        break;
    }
    var verdicts = EvidenceValidator.Validate(requirements, proposed, resume, facts);
    var (correct, misses) = tally.Add(evalCase.Requirements, verdicts);
    if (record is not null)
    {
        var one = new Tally(statuses);
        one.Add(evalCase.Requirements, verdicts);
        var after = usage.Summarise();
        record.Cases.Add(new CaseResult(
            caseFile, one.Right, one.Total, one.Unsupported, one.CitedLines, one.RelevantLines,
            (after?.Calls ?? 0) - (before?.Calls ?? 0),
            (after?.InputTokens ?? 0) - (before?.InputTokens ?? 0),
            (after?.OutputTokens ?? 0) - (before?.OutputTokens ?? 0),
            (after?.DurationMs ?? 0) - (before?.DurationMs ?? 0)));
        record.Save(recordPath!);
    }

    quoting |= proposed.Any(match => match.Quotes is not null);
    var lineNumbersOnly = proposed
        .Select(match => match.Quotes is null
            ? match
            : match with { ResumeLines = match.Quotes.Select(quote => quote.Line).ToList(), Quotes = null })
        .ToList();
    unquoted.Add(evalCase.Requirements, EvidenceValidator.Validate(requirements, lineNumbersOnly, resume, facts));

    Console.WriteLine($"{evalCase.Name,-30} {correct}/{verdicts.Count}");
    perCase.Add((evalCase.Name, $"{correct}/{verdicts.Count}"));
    if (showMisses) misses.ForEach(Console.WriteLine);
}

var accuracy = tally.Accuracy;

Console.WriteLine();
Console.WriteLine($"Accuracy: {tally.Right}/{tally.Total} ({accuracy:P1})");
Console.WriteLine($"Unsupported claims: {tally.Unsupported} (verdict proven or partly proven, label missing)");
if (tally.Unanswered > 0) Console.WriteLine($"No usable answer: {tally.Unanswered} requirements, counted as wrong");
Console.WriteLine($"Evidence lines: {tally.Evidence}");
if (quoting)
{
    Console.WriteLine();
    Console.WriteLine("Without the quote check, counting every cited line that exists:");
    Console.WriteLine($"  Accuracy: {unquoted.Right}/{unquoted.Total} ({unquoted.Accuracy:P1}), unsupported claims: {unquoted.Unsupported}");
    Console.WriteLine($"  Evidence lines: {unquoted.Evidence}");
}
Console.WriteLine();
Console.WriteLine($"{"expected \\ predicted",-22}{"confirmed",10}{"partial",10}{"missing",10}");
foreach (var expected in statuses)
{
    Console.WriteLine($"{expected.ToString().ToLowerInvariant(),-22}" +
        string.Concat(statuses.Select(predicted => $"{tally.Confusion[expected][predicted],10}")));
}

// A summary for a CI run's page: the figures and each case's result.
if (Option("--markdown") is { } markdownPath)
{
    var markdown = new System.Text.StringBuilder();
    markdown.AppendLine($"### Matching evaluation: {matcher.EngineName}").AppendLine();
    markdown.AppendLine("| | |").AppendLine("|---|---|");
    markdown.AppendLine($"| Accuracy | {tally.Right} of {tally.Total} ({accuracy:P1}) |");
    markdown.AppendLine($"| Unsupported claims | {tally.Unsupported} |");
    markdown.AppendLine($"| Evidence lines | {tally.Evidence} |");
    if (quoting) markdown.AppendLine($"| Without the quote check | {unquoted.Right} of {unquoted.Total}, evidence lines {unquoted.Evidence} |");
    if (stoppedAt is not null) markdown.AppendLine($"| Stopped early | at {stoppedAt}, usually the daily quota |");
    markdown.AppendLine().AppendLine("| Case | Correct |").AppendLine("|---|---|");
    foreach (var (name, result) in perCase) markdown.AppendLine($"| {name} | {result} |");
    File.WriteAllText(markdownPath, markdown.ToString());
}

if (stoppedAt is not null)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine($"Stopped early. Resume with: --from {stoppedAt.Split('-')[0]}");
    return 3;
}

if (accuracy < minAccuracy)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine($"Accuracy {accuracy:P1} is below the required {minAccuracy:P1}.");
    return 1;
}
return 0;

// The table and chart for the README, from every file --record wrote in evals/results.
int WriteComparison()
{
    var folder = Option("--results") ?? Path.Combine("evals", "results");
    var prices = JsonSerializer.Deserialize<PriceList>(File.ReadAllText(Option("--prices") ?? Path.Combine("evals", "prices.json")), ApiJson.Options)!;
    var setSize = int.Parse(Option("--set-size") ?? "10", CultureInfo.InvariantCulture);
    var records = Directory.GetFiles(folder, "*.json")
        .Select(path => JsonSerializer.Deserialize<RunRecord>(File.ReadAllText(path), ApiJson.Options)!);
    var promptOrder = MatchPrompts.All.Select(p => p.Version).ToList();
    var rows = Comparison.Rows(records, prices, promptOrder);

    var table = Comparison.Markdown(rows, prices, setSize);
    File.WriteAllText(Path.Combine(folder, "comparison.md"), table);
    File.WriteAllText(Path.Combine(folder, "comparison.svg"), Comparison.Chart(rows, promptOrder));
    Console.Write(table);
    Console.WriteLine();
    Console.WriteLine($"Wrote comparison.md and comparison.svg in {folder}.");
    return 0;
}

async Task<int> EvaluateExtractionAsync()
{
    IRequirementExtractor extractor = llm is null ? new KeywordRequirementExtractor() : new LlmRequirementExtractor(llm);
    Console.WriteLine($"Extractor: {(llm is null ? "keyword" : "model")}");
    Console.WriteLine();

    var (result, stopped) = await ExtractionEval.RunAsync(extractor, from, WithRetriesAsync<IReadOnlyList<ExtractedRequirement>>);
    var recall = result.Labelled == 0 ? 0 : (double)result.Found / result.Labelled;
    var precision = result.Extracted == 0 ? 0 : (double)result.Real / result.Extracted;
    var importance = result.Found == 0 ? 0 : (double)result.ImportanceRight / result.Found;

    Console.WriteLine();
    Console.WriteLine($"Recall:     {result.Found}/{result.Labelled} ({recall:P1}) of the labelled requirements found");
    Console.WriteLine($"Precision:  {result.Real}/{result.Extracted} ({precision:P1}) of the extracted requirements are real");
    Console.WriteLine($"Importance: {result.ImportanceRight}/{result.Found} ({importance:P1}) of the found ones marked required or optional correctly");

    if (stopped is not null)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine($"Stopped early. Resume with: --suite extraction --from {stopped.Split('-')[0]}");
        return 3;
    }

    var minRecall = double.Parse(Option("--min-recall") ?? "0", CultureInfo.InvariantCulture);
    var minPrecision = double.Parse(Option("--min-precision") ?? "0", CultureInfo.InvariantCulture);
    if (recall < minRecall || precision < minPrecision)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine($"Below the required recall {minRecall:P1} or precision {minPrecision:P1}.");
        return 1;
    }
    return 0;
}

// A hosted model is sometimes briefly overloaded. One refused call should not throw away
// a whole evaluation run, so each case gets a few attempts.
static async Task<T> WithRetriesAsync<T>(Func<Task<T>> call)
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            return await call();
        }
        // An unusable answer is not retried: the app does not retry it either.
        catch (LlmUnavailableException ex) when (ex is not LlmAnswerException && attempt < 4)
        {
            await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
        }
    }
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

/// <param name="Resume">The resume, one entry per line.</param>
record EvalCase(string Name, string[] Resume, GitHubFact[]? GitHubFacts, LabelledRequirement[] Requirements);

/// <param name="Why">The reasoning behind the label, for whoever reviews or extends the set.</param>
/// <param name="Evidence">
/// For a requirement that is met or partly met, the resume lines that show it. A line cited
/// outside this list exists but does not prove the requirement. Empty when only GitHub shows it.
/// </param>
record LabelledRequirement(string Text, Importance Importance, MatchStatus Expected, string Why, int[]? Evidence = null);

/// <summary>Verdicts counted against the labels.</summary>
class Tally(MatchStatus[] statuses)
{
    /// <summary>Confusion[expected][predicted].</summary>
    public Dictionary<MatchStatus, Dictionary<MatchStatus, int>> Confusion { get; } =
        statuses.ToDictionary(expected => expected, _ => statuses.ToDictionary(predicted => predicted, _ => 0));

    public int CitedLines { get; private set; }
    public int RelevantLines { get; private set; }

    /// <summary>Requirements of cases the model gave no usable answer for; each counts as wrong.</summary>
    public int Unanswered { get; private set; }

    public void AddUnanswered(int requirements) => Unanswered += requirements;

    public int Total => Confusion.Values.Sum(row => row.Values.Sum()) + Unanswered;
    public int Right => statuses.Sum(status => Confusion[status][status]);
    public double Accuracy => Total == 0 ? 0 : (double)Right / Total;

    // The costliest mistake for this product: telling someone a requirement is met when
    // nothing shows it.
    public int Unsupported => Confusion[MatchStatus.Missing][MatchStatus.Confirmed] + Confusion[MatchStatus.Missing][MatchStatus.Partial];

    /// <summary>Of the lines cited for requirements that are met, how many show the requirement.</summary>
    public string Evidence => CitedLines == 0
        ? "none cited"
        : $"{RelevantLines}/{CitedLines} ({(double)RelevantLines / CitedLines:P1}) of the lines cited for a met requirement show it";

    /// <summary>Counts one case: the verdicts that are right, and a note on each wrong verdict or wrong line.</summary>
    public (int Correct, List<string> Misses) Add(LabelledRequirement[] labels, IReadOnlyList<RequirementMatch> verdicts)
    {
        var correct = 0;
        var misses = new List<string>();
        for (var index = 0; index < verdicts.Count; index++)
        {
            var (label, verdict) = (labels[index], verdicts[index]);
            Confusion[label.Expected][verdict.Status]++;
            if (verdict.Status == label.Expected) correct++;
            else misses.Add($"    {label.Text}: expected {label.Expected}, got {verdict.Status}. {verdict.Reason}");

            // Lines are judged only where the label and the verdict both say the requirement is
            // met at least in part; a wrong verdict is already counted above.
            if (label.Evidence is { } relevant && label.Expected != MatchStatus.Missing && verdict.Status != MatchStatus.Missing)
            {
                CitedLines += verdict.ResumeLines.Count;
                RelevantLines += verdict.ResumeLines.Count(relevant.Contains);
                foreach (var line in verdict.ResumeLines.Where(line => !relevant.Contains(line)))
                    misses.Add($"    {label.Text}: cites line {line}, which does not show it.");
            }
        }
        return (correct, misses);
    }
}
