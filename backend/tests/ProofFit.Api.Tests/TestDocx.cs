using System.IO.Compression;
using System.Security;
using System.Text;

namespace ProofFit.Api.Tests;

/// <summary>Builds small Word documents in memory so tests need no fixture files.</summary>
public static class TestDocx
{
    /// <summary>One paragraph per line, each a single plain run.</summary>
    public static byte[] WithLines(params string[] lines) =>
        WithBody(string.Concat(lines.Select(line => $"<w:p>{Run(line)}</w:p>")));

    /// <summary>A run of text, with optional run properties such as <c>&lt;w:vanish/&gt;</c>.</summary>
    public static string Run(string text, string properties = "") =>
        $"<w:r>{(properties.Length > 0 ? $"<w:rPr>{properties}</w:rPr>" : "")}<w:t xml:space=\"preserve\">{SecurityElement.Escape(text)}</w:t></w:r>";

    /// <summary>A document whose body holds the given WordprocessingML.</summary>
    public static byte[] WithBody(string bodyXml) => Zip(new()
    {
        ["[Content_Types].xml"] = """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""",
        ["word/document.xml"] = $"""<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{bodyXml}</w:body></w:document>""",
    });

    public static byte[] Zip(Dictionary<string, string> entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }
        return buffer.ToArray();
    }
}
