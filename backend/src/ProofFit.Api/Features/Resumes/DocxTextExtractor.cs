using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Resumes;

/// <summary>
/// Reads the text of a Word document (.docx), one paragraph per line, leaving out text a
/// person reading it cannot see, as <see cref="PdfTextExtractor"/> does for a PDF.
/// </summary>
/// <remarks>
/// A .docx is a zip archive whose body is word/document.xml. It is read directly, with no
/// Office library: only paragraphs, runs, tabs and breaks matter here. The archive entry's
/// size is checked before it is unpacked, since a small file can expand to gigabytes.
/// Hidden, white and tiny text is recognised from a run's own formatting; formatting that
/// comes from a style is not followed.
/// </remarks>
public class DocxTextExtractor
{
    // The body of a ten-page resume is well under a megabyte of XML.
    private const long MaxDocumentXmlBytes = 10 * 1024 * 1024;

    // Word stores font sizes in half-points: six is three points, the PDF reader's limit too.
    private const int MinReadableHalfPoints = 6;

    // 242 of 255 is the PDF reader's 0.95.
    private const int NearWhite = 242;

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <exception cref="ResumeReadException">The file is not a .docx that can be read, or holds too much text.</exception>
    public ExtractedText Extract(Stream docx)
    {
        XDocument document;
        try
        {
            using var archive = new ZipArchive(docx, ZipArchiveMode.Read);
            var body = archive.GetEntry("word/document.xml")
                ?? throw new ResumeReadException("The file is not a readable Word document.");
            if (body.Length > MaxDocumentXmlBytes)
                throw new ResumeReadException("The Word document is too large to be a resume.");

            // No DTDs and no external entities: the XML came from whoever uploaded the file.
            using var stream = body.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException)
        {
            throw new ResumeReadException("The file is not a readable Word document.", ex);
        }

        var lines = new List<string>();
        var ignored = 0;
        var length = 0;

        // Paragraphs in document order, those in tables and text boxes included.
        foreach (var paragraph in document.Descendants(W + "p"))
        {
            var line = new StringBuilder();
            foreach (var run in RunsOf(paragraph))
            {
                var visible = !IsHidden(run);
                foreach (var part in run.Elements())
                {
                    if (part.Name == W + "t")
                    {
                        if (visible) line.Append(part.Value);
                        else ignored += part.Value.Count(c => !char.IsWhiteSpace(c));
                    }
                    else if (visible && part.Name == W + "tab")
                    {
                        line.Append(' ');
                    }
                    // A line break within a paragraph (Shift+Enter) starts a new line, as it looks
                    // on the page, so the report can cite each line on its own.
                    else if (visible && (part.Name == W + "br" || part.Name == W + "cr"))
                    {
                        line.Append('\n');
                    }
                }
            }

            foreach (var text in line.ToString().Split('\n').Select(part => part.Trim()).Where(part => part.Length > 0))
            {
                lines.Add(text);
                length += text.Length + 1;
                if (length > Limits.ResumeTextLength)
                    throw new ResumeReadException($"The document holds more than {Limits.ResumeTextLengthShown} characters of text, which is too long for a resume.");
            }
        }

        return new ExtractedText(string.Join('\n', lines), PageCount: 0, ignored);
    }

    // A paragraph's own runs, including those inside hyperlinks, tracked insertions and the
    // like, but not the runs of another paragraph nested inside it (a text box).
    private static IEnumerable<XElement> RunsOf(XElement paragraph) =>
        paragraph.Descendants(W + "r").Where(run => run.Ancestors(W + "p").First() == paragraph);

    private static bool IsHidden(XElement run)
    {
        if (run.Element(W + "rPr") is not { } properties) return false;

        if (IsOn(properties.Element(W + "vanish")) || IsOn(properties.Element(W + "specVanish"))) return true;
        if (IsNearWhite((string?)properties.Element(W + "color")?.Attribute(W + "val"))) return true;
        return int.TryParse((string?)properties.Element(W + "sz")?.Attribute(W + "val"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var size)
            && size < MinReadableHalfPoints;
    }

    // <w:vanish/> is on; <w:vanish w:val="0"/>, "false" or "off" turns it off.
    private static bool IsOn(XElement? toggle) =>
        toggle is not null && (string?)toggle.Attribute(W + "val") is not ("0" or "false" or "off");

    private static bool IsNearWhite(string? hex)
    {
        if (hex is not { Length: 6 } || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return false;
        return ((rgb >> 16) & 0xFF) >= NearWhite && ((rgb >> 8) & 0xFF) >= NearWhite && (rgb & 0xFF) >= NearWhite;
    }
}
