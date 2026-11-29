using System.Text;

namespace ProofFit.Api.Features.Analyses.Matching;

/// <summary>
/// Finds words a matcher quoted in a line of the resume, the way a reader would check a
/// quotation: ignoring case, runs of spaces, and the difference between typographic and plain
/// quotes and dashes, but only at word boundaries, so "Java" is not found in "JavaScript".
/// </summary>
public static class QuoteFinder
{
    private static readonly string[] Ellipses = ["...", "…"];

    /// <summary>
    /// The parts of a quote that must each be found. A model shortens a long passage with an
    /// ellipsis, so the text on either side of one is a quote of its own. Parts with no letter
    /// or digit are left out: they would be found anywhere.
    /// </summary>
    public static IReadOnlyList<string> Pieces(string quote) =>
        quote.Split(Ellipses, StringSplitOptions.None)
            .Select(Clean)
            .Where(piece => piece.Any(char.IsLetterOrDigit))
            .ToList();

    /// <summary>The words of <paramref name="line"/> that <paramref name="piece"/> quotes, exactly as the line has them; null when it does not.</summary>
    public static string? Find(string line, string piece)
    {
        var (text, map) = Normalize(line);
        var (wanted, _) = Normalize(Clean(piece));
        if (wanted.Length == 0) return null;

        for (var at = text.IndexOf(wanted, StringComparison.Ordinal); at >= 0; at = text.IndexOf(wanted, at + 1, StringComparison.Ordinal))
        {
            var end = at + wanted.Length;
            var startsAtWord = !char.IsLetterOrDigit(wanted[0]) || at == 0 || !char.IsLetterOrDigit(text[at - 1]);
            var endsAtWord = !char.IsLetterOrDigit(wanted[^1]) || end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (startsAtWord && endsAtWord) return line[map[at]..(map[end - 1] + 1)];
        }
        return null;
    }

    // Quotation marks around the quote, and a full stop or comma after it, are the model's
    // punctuation rather than the resume's.
    private static string Clean(string piece)
    {
        string before;
        do
        {
            before = piece;
            piece = piece.Trim().Trim(QuoteMarks).TrimEnd('.', ',', ';', ':');
        } while (piece != before);
        return piece;
    }

    private static readonly char[] QuoteMarks = ['"', '\'', '«', '»', '“', '”', '‘', '’', '`'];

    // The text folded for comparison, and for each of its characters the index of the
    // character in the original it came from, so a match can be cut out of the original.
    private static (string Text, List<int> Map) Normalize(string value)
    {
        var text = new StringBuilder(value.Length);
        var map = new List<int>(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var c = value[index];
            if (char.IsWhiteSpace(c))
            {
                if (text.Length > 0 && text[^1] == ' ') continue;
                c = ' ';
            }
            else
            {
                c = c switch
                {
                    '‘' or '’' or '‛' or 'ʼ' => '\'',
                    '“' or '”' or '„' => '"',
                    '‐' or '‑' or '‒' or '–' or '—' or '−' => '-',
                    _ => char.ToLowerInvariant(c),
                };
            }
            text.Append(c);
            map.Add(index);
        }
        return (text.ToString(), map);
    }
}
