using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using ProofFit.Api.Features.Resumes;

namespace ProofFit.Api.Tests;

[Collection(ApiCollection.Name)]
public class ResumeEndpointsTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Upload_stores_the_extracted_text_and_returns_it()
    {
        var pdf = TestPdf.WithLines("Vlad, full-stack developer", "ASP.NET Core, React, Docker");

        var response = await Upload(pdf, "resume.pdf");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ResumeResponse>();
        Assert.NotNull(created);
        Assert.Equal("resume.pdf", created.FileName);
        Assert.Equal(1, created.PageCount);
        Assert.Equal("Vlad, full-stack developer\nASP.NET Core, React, Docker", created.Text);

        // The Location header points at the stored resume.
        var fetched = await _client.GetFromJsonAsync<ResumeResponse>(response.Headers.Location);
        Assert.Equal(created, fetched);
    }

    [Fact]
    public async Task Upload_rejects_a_file_that_is_neither_a_pdf_nor_a_word_document()
    {
        var response = await Upload(Encoding.UTF8.GetBytes("just some text"), "resume.pdf");

        await AssertFileError(response, "The file is not a readable PDF or Word document (.docx).");
    }

    [Fact]
    public async Task Upload_rejects_a_file_that_only_starts_like_a_pdf()
    {
        var response = await Upload(Encoding.UTF8.GetBytes("%PDF-1.7 and nothing else"), "resume.pdf");

        await AssertFileError(response, "The file is not a readable PDF.");
    }

    [Fact]
    public async Task Upload_reads_a_word_document_whatever_its_name()
    {
        var docx = TestDocx.WithLines("Backend developer", "ASP.NET Core and PostgreSQL");

        // The content decides the format, so a misnamed file is still read.
        var response = await Upload(docx, "resume.pdf");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ResumeResponse>();
        Assert.Equal(("resume.pdf", 0, "Backend developer\nASP.NET Core and PostgreSQL"), (created!.FileName, created.PageCount, created.Text));
    }

    [Fact]
    public async Task Upload_rejects_a_word_document_with_no_text()
    {
        var response = await Upload(TestDocx.WithBody("<w:p/>"), "empty.docx");

        await AssertFileError(response, "The document has no text.");
    }

    [Fact]
    public async Task Pasted_text_is_stored_with_its_lines()
    {
        var response = await _client.PostAsJsonAsync("/api/resumes/text", new PastedResumeRequest(
            "  Backend developer   \r\nFive years with ASP.NET Core and PostgreSQL\r\n\r\nDocker in production\n"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ResumeResponse>();
        Assert.Equal("Pasted text", created!.FileName);
        Assert.Equal(0, created.PageCount);
        Assert.Equal("Backend developer\nFive years with ASP.NET Core and PostgreSQL\n\nDocker in production", created.Text);
        Assert.Equal(created, await _client.GetFromJsonAsync<ResumeResponse>(response.Headers.Location));
    }

    [Theory]
    [InlineData(null, "Paste at least 50 characters of the resume.")]
    [InlineData("   Too short.   ", "Paste at least 50 characters of the resume.")]
    public async Task Pasted_text_must_be_long_enough_to_be_a_resume(string? text, string expected)
    {
        var response = await _client.PostAsJsonAsync("/api/resumes/text", new PastedResumeRequest(text));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal([expected], problem!.Errors["text"]);
    }

    [Fact]
    public async Task Pasted_text_cannot_be_longer_than_a_resume()
    {
        var response = await _client.PostAsJsonAsync("/api/resumes/text", new PastedResumeRequest(new string('x', 40_001)));

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal(["The text is longer than 40,000 characters, which is too long for a resume."], problem!.Errors["text"]);
    }

    [Fact]
    public async Task Upload_rejects_a_pdf_with_too_many_pages()
    {
        var pages = Enumerable.Range(1, 11).Select(n => new[] { $"Page {n}" }).ToArray();

        var response = await Upload(TestPdf.WithPages(pages), "thesis.pdf");

        await AssertFileError(response, "The PDF has 11 pages. A resume can have at most 10.");
    }

    [Fact]
    public async Task Upload_rejects_a_pdf_without_selectable_text()
    {
        var response = await Upload(TestPdf.Blank(), "scan.pdf");

        await AssertFileError(response, "The PDF has no selectable text. A scanned resume has to be exported as text first.");
    }

    [Fact]
    public async Task Upload_rejects_an_empty_file()
    {
        var response = await Upload([], "empty.pdf");

        await AssertFileError(response, "The file is empty.");
    }

    [Fact]
    public async Task Upload_keeps_only_the_file_name_from_a_client_path()
    {
        var response = await Upload(TestPdf.WithLines("Resume"), "../../etc/resume.pdf");

        var created = await response.Content.ReadFromJsonAsync<ResumeResponse>();
        Assert.Equal("resume.pdf", created?.FileName);
    }

    [Fact]
    public async Task Get_returns_404_for_an_unknown_id()
    {
        var response = await _client.GetAsync($"/api/resumes/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<HttpResponseMessage> Upload(byte[] content, string fileName)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return _client.PostAsync("/api/resumes", new MultipartFormDataContent { { file, "file", fileName } });
    }

    private static async Task AssertFileError(HttpResponseMessage response, string expected)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal([expected], problem.Errors["file"]);
    }
}
