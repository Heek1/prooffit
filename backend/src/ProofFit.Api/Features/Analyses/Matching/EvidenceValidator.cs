using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Analyses.Matching;

/// <summary>
/// Turns a matcher's proposals into verdicts the report can stand behind. This is the
/// guarantee the product makes: a requirement is never shown as met unless the evidence it
/// cites really exists, as a line of the resume or a fact from the candidate's GitHub. When
/// the matcher quotes the words it relies on, the words must also be in the line it cites.
/// </summary>
public static class EvidenceValidator
{
    private const int MaxReasonLength = 300;
    private const int MaxQuotes = 20;

    public static IReadOnlyList<RequirementMatch> Validate(
        IReadOnlyList<Requirement> requirements,
        IReadOnlyList<ProposedMatch> proposed,
        NumberedText resume,
        IReadOnlyList<GitHubFact> gitHubFacts)
    {
        // A matcher may answer the same requirement twice or invent ids; the first answer
        // for a known id wins and the rest are ignored.
        var byRequirement = new Dictionary<string, ProposedMatch>(StringComparer.Ordinal);
        foreach (var match in proposed) byRequirement.TryAdd(match.RequirementId, match);

        var knownFacts = gitHubFacts.Select(fact => fact.Id).ToHashSet(StringComparer.Ordinal);

        return requirements.Select(requirement =>
        {
            if (!byRequirement.TryGetValue(requirement.Id, out var match))
                return Verdict(requirement, MatchStatus.Missing, "The matcher gave no verdict for this requirement.", [], []);

            if (match.Status == MatchStatus.Missing)
                return Verdict(requirement, MatchStatus.Missing, match.Reason, [], []);

            var quotes = match.Quotes is { } offered ? Checked(offered, resume) : [];
            var lines = match.Quotes is null
                ? (match.ResumeLines ?? []).Where(resume.HasContent).Distinct().Order().ToList()
                : quotes.Select(quote => quote.Line).Distinct().Order().ToList();
            var facts = (match.GitHubFacts ?? []).Where(knownFacts.Contains).Distinct().ToList();

            return lines.Count > 0 || facts.Count > 0
                ? Verdict(requirement, match.Status, match.Reason, lines, facts, quotes)
                // The claim came with no evidence that checks out, so the claim is dropped
                // along with the reason that argued for it.
                : Verdict(requirement, MatchStatus.Missing, "No line in the resume or fact from GitHub supports this.", [], []);
        }).ToList();
    }

    /// <summary>
    /// The quotes that are really in the resume. A line number that exists says nothing about
    /// whether the line is about the requirement; the quoted words do, and they must be in the
    /// line that is cited. A model sometimes numbers the line next to the one it means, so a
    /// quote found in exactly one other line is moved there. A quote that is nowhere, or in
    /// several lines and not the cited one, is dropped.
    /// </summary>
    private static List<ResumeQuote> Checked(IReadOnlyList<ResumeQuote> offered, NumberedText resume)
    {
        var found = new List<ResumeQuote>();
        foreach (var quote in offered)
        {
            foreach (var piece in QuoteFinder.Pieces(quote.Text ?? ""))
            {
                if (Locate(piece, quote.Line, resume) is not { } located) continue;
                if (found.Any(seen => seen.Line == located.Line && string.Equals(seen.Text, located.Text, StringComparison.OrdinalIgnoreCase))) continue;
                found.Add(located);
                if (found.Count == MaxQuotes) return found;
            }
        }
        return found;
    }

    private static ResumeQuote? Locate(string piece, int cited, NumberedText resume)
    {
        if (resume.HasContent(cited) && QuoteFinder.Find(resume[cited], piece) is { } inCited)
            return new ResumeQuote(cited, inCited);

        var elsewhere = Enumerable.Range(1, resume.Lines.Count)
            .Where(resume.HasContent)
            .Select(line => (Line: line, Text: QuoteFinder.Find(resume[line], piece)))
            .Where(candidate => candidate.Text is not null)
            .Take(2)
            .ToList();
        return elsewhere.Count == 1 ? new ResumeQuote(elsewhere[0].Line, elsewhere[0].Text!) : null;
    }

    private static RequirementMatch Verdict(
        Requirement requirement, MatchStatus status, string? reason, IReadOnlyList<int> lines, IReadOnlyList<string> facts,
        IReadOnlyList<ResumeQuote>? quotes = null)
    {
        reason = reason?.Trim() ?? "";
        if (reason.Length == 0) reason = "No explanation was given.";
        if (reason.Length > MaxReasonLength) reason = reason[..MaxReasonLength].TrimEnd() + "…";

        return new RequirementMatch(
            requirement.Id, requirement.Text, requirement.Importance, requirement.VacancyLine, status, reason, lines, facts, quotes ?? []);
    }
}
