using System.Net;
using System.Text;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Vacancies;

/// <summary>A vacancy read from a page, for the visitor to check before comparing.</summary>
/// <param name="Truncated">True when the page held more text than a vacancy may have.</param>
public record VacancyDraft(string Title, string Text, bool Truncated);

/// <summary>
/// Turns a job posting's page into a title and plain text, one line per paragraph or list
/// item, so the report can cite the lines a requirement came from. Job boards usually embed
/// the posting as schema.org JobPosting data, which is used when present; otherwise the
/// page's main content is read, without navigation, headers, footers and scripts.
/// </summary>
public static class VacancyPageReader
{
    // Older Ukrainian and Russian sites still serve windows-1251, which .NET knows only once
    // the code-page encodings are registered.
    static VacancyPageReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static readonly string[] Clutter =
        ["script", "style", "noscript", "template", "svg", "iframe", "nav", "header", "footer", "aside", "form", "button"];

    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "blockquote", "dd", "div", "dl", "dt", "figcaption", "h1", "h2", "h3", "h4", "h5", "h6",
        "hr", "li", "main", "ol", "p", "pre", "section", "table", "td", "th", "tr", "ul",
    };

    public static VacancyDraft Read(FetchedPage page)
    {
        var (title, text) = page.MediaType == "text/plain"
            ? ("", Decode(page).ReplaceLineEndings("\n"))
            : ReadHtml(page);
        return Draft(title, text);
    }

    private static (string Title, string Text) ReadHtml(FetchedPage page)
    {
        var document = new HtmlParser().ParseDocument(Decode(page));

        if (JobPosting(document) is { } posting) return posting;

        foreach (var element in document.QuerySelectorAll(string.Join(',', Clutter)).ToList()) element.Remove();
        var root = document.QuerySelector("main, [role=main], article") ?? document.Body;

        var title = Meta(document, "og:title")
            ?? document.QuerySelector("h1")?.TextContent
            ?? document.Title
            ?? "";
        return (title, root is null ? "" : Lines(root));
    }

    // <script type="application/ld+json"> holding a JobPosting, alone, in a list, or in an @graph.
    private static (string, string)? JobPosting(IDocument document)
    {
        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json']"))
        {
            JsonDocument json;
            try
            {
                json = JsonDocument.Parse(script.TextContent);
            }
            catch (JsonException)
            {
                continue;
            }

            using (json)
            {
                if (FindPosting(json.RootElement) is not { } posting) continue;
                var description = posting.TryGetProperty("description", out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? ""
                    : "";
                // Some boards escape the description's HTML a second time.
                if (description.Contains("&lt;", StringComparison.Ordinal)) description = WebUtility.HtmlDecode(description);

                var body = new HtmlParser().ParseDocument($"<body>{description}</body>").Body!;
                var title = posting.TryGetProperty("title", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() ?? "" : "";
                var text = Lines(body);
                if (text.Length > 0) return (title, text);
            }
        }
        return null;
    }

    private static JsonElement? FindPosting(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    if (FindPosting(item) is { } found) return found;
                return null;
            case JsonValueKind.Object:
                if (element.TryGetProperty("@type", out var type) && Names(type).Contains("JobPosting")) return element.Clone();
                return element.TryGetProperty("@graph", out var graph) ? FindPosting(graph) : null;
            default:
                return null;
        }
    }

    private static IEnumerable<string?> Names(JsonElement type) =>
        type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(item => item.ToString()) : [type.ToString()];

    private static string? Meta(IDocument document, string property) =>
        document.QuerySelector($"meta[property='{property}']")?.GetAttribute("content") is { Length: > 0 } content ? content : null;

    // Text with a line for each block and list item. Runs of spaces inside a line collapse,
    // as a browser shows them, and blank lines are dropped.
    private static string Lines(INode root)
    {
        var text = new StringBuilder();
        Walk(root, text);

        var lines = new List<string>();
        foreach (var raw in text.ToString().Split('\n'))
        {
            var line = string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            // Blank lines carry nothing to cite, and an empty list item is just its marker.
            if (line.Length == 0 || line == "-") continue;
            lines.Add(line);
        }
        return string.Join('\n', lines).Trim();
    }

    private static void Walk(INode node, StringBuilder text)
    {
        foreach (var child in node.ChildNodes)
        {
            // A line break in the source is only a space on the page.
            if (child is IText) text.Append(child.TextContent.Replace('\n', ' ').Replace('\r', ' '));
            else if (child is IElement element)
            {
                var name = element.LocalName;
                if (name == "br") { text.Append('\n'); continue; }
                var block = Blocks.Contains(name);
                if (block) text.Append('\n');
                if (name == "li") text.Append("- ");
                Walk(element, text);
                if (block) text.Append('\n');
            }
        }
    }

    private static string Decode(FetchedPage page)
    {
        Encoding encoding;
        try
        {
            encoding = page.Charset is { Length: > 0 } charset ? Encoding.GetEncoding(charset.Trim('"')) : Encoding.UTF8;
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
        }
        return encoding.GetString(page.Body);
    }

    private static VacancyDraft Draft(string title, string text)
    {
        title = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (title.Length > Limits.VacancyTitleLength) title = title[..Limits.VacancyTitleLength].TrimEnd();

        // Cut at the last whole line that fits, so no requirement is split in half.
        var truncated = text.Length > Limits.VacancyTextMaxLength;
        if (truncated)
        {
            var end = text.LastIndexOf('\n', Limits.VacancyTextMaxLength);
            text = text[..(end > 0 ? end : Limits.VacancyTextMaxLength)].TrimEnd();
        }
        return new VacancyDraft(title, text, truncated);
    }
}
