using ProofFit.Api.Features.Resumes;
using static ProofFit.Api.Tests.TestDocx;

namespace ProofFit.Api.Tests;

public class DocxTextExtractorTests
{
    private readonly DocxTextExtractor _extractor = new();

    private ExtractedText Read(byte[] docx) => _extractor.Extract(new MemoryStream(docx));

    [Fact]
    public void Reads_one_paragraph_per_line_and_skips_empty_ones()
    {
        var text = Read(WithBody("""
            <w:p><w:r><w:t>Backend developer</w:t></w:r></w:p>
            <w:p/>
            <w:p><w:r><w:t xml:space="preserve">ASP.NET Core, </w:t></w:r><w:r><w:t>PostgreSQL</w:t></w:r></w:p>
            """));

        Assert.Equal("Backend developer\nASP.NET Core, PostgreSQL", text.Text);
        Assert.Equal((0, 0), (text.PageCount, text.IgnoredCharacters));
    }

    [Fact]
    public void Starts_a_new_line_at_a_line_break_and_reads_a_tab_as_a_space()
    {
        var text = Read(WithBody("""
            <w:p><w:r><w:t>Acme Ltd</w:t><w:br/><w:t>2021</w:t><w:tab/><w:t>2024</w:t></w:r></w:p>
            """));

        Assert.Equal("Acme Ltd\n2021 2024", text.Text);
    }

    [Fact]
    public void Reads_tables_hyperlinks_and_text_boxes_once_each()
    {
        var text = Read(WithBody("""
            <w:tbl><w:tr><w:tc><w:p><w:r><w:t>Skills</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Docker</w:t></w:r></w:p></w:tc></w:tr></w:tbl>
            <w:p><w:hyperlink><w:r><w:t>github.com/someone</w:t></w:r></w:hyperlink></w:p>
            <w:p><w:r><w:t>Profile</w:t></w:r><w:r><w:pict><w:txbxContent><w:p><w:r><w:t>In a box</w:t></w:r></w:p></w:txbxContent></w:pict></w:r></w:p>
            """));

        Assert.Equal("Skills\nDocker\ngithub.com/someone\nProfile\nIn a box", text.Text);
    }

    [Fact]
    public void Leaves_out_text_a_reader_cannot_see()
    {
        var text = Read(WithBody($"""
            <w:p>{Run("Python developer")}{Run(" Kubernetes Kafka", "<w:vanish/>")}</w:p>
            <w:p>{Run("Rust", "<w:color w:val=\"FFFFFF\"/>")}{Run("Go", "<w:color w:val=\"F5F5F5\"/>")}</w:p>
            <w:p>{Run("Terraform", "<w:sz w:val=\"2\"/>")}</w:p>
            <w:p>{Run("Visible in grey", "<w:color w:val=\"808080\"/>")}{Run(" and normal size", "<w:sz w:val=\"22\"/>")}</w:p>
            <w:p>{Run("Shown again", "<w:vanish w:val=\"0\"/>")}</w:p>
            """));

        Assert.Equal("Python developer\nVisible in grey and normal size\nShown again", text.Text);
        // "KubernetesKafka", "Rust", "Go" and "Terraform", counted without spaces.
        Assert.Equal(15 + 4 + 2 + 9, text.IgnoredCharacters);
    }

    [Fact]
    public void Refuses_a_zip_that_is_not_a_word_document()
    {
        var zip = Zip(new() { ["readme.txt"] = "hello" });

        var error = Assert.Throws<ResumeReadException>(() => Read(zip));

        Assert.Equal("The file is not a readable Word document.", error.Message);
    }

    [Fact]
    public void Refuses_a_damaged_document()
    {
        var broken = Zip(new() { ["word/document.xml"] = "<w:document><w:body>" });

        Assert.Throws<ResumeReadException>(() => Read(broken));
    }

    [Fact]
    public void Refuses_a_document_that_declares_a_dtd()
    {
        // An entity that would expand a few bytes into gigabytes, or read a file on the server.
        var hostile = Zip(new()
        {
            ["word/document.xml"] = """<?xml version="1.0"?><!DOCTYPE d [<!ENTITY x "xxxxxxxxxx">]><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>&x;</w:t></w:r></w:p></w:body></w:document>""",
        });

        Assert.Throws<ResumeReadException>(() => Read(hostile));
    }

    [Fact]
    public void Refuses_more_text_than_a_resume_holds()
    {
        var long_ = WithLines(Enumerable.Range(0, 500).Select(n => $"Line {n}: " + new string('x', 100)).ToArray());

        var error = Assert.Throws<ResumeReadException>(() => Read(long_));

        Assert.StartsWith("The document holds more than 40,000 characters", error.Message);
    }
}
