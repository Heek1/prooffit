using Microsoft.AspNetCore.Http.HttpResults;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Resumes;

/// <param name="PageCount">Pages of a PDF; 0 for a Word document or pasted text, which have none of their own.</param>
public record ResumeResponse(Guid Id, string FileName, int PageCount, string Text, DateTimeOffset UploadedAt, int IgnoredCharacters)
{
    public static ResumeResponse From(Resume resume) =>
        new(resume.Id, resume.FileName, resume.PageCount, resume.Text, resume.UploadedAt, resume.IgnoredCharacters);
}

public record PastedResumeRequest(string? Text);

public static class ResumeEndpoints
{
    /// <summary>The name a pasted resume is shown under.</summary>
    public const string PastedName = "Pasted text";

    public static IEndpointRouteBuilder MapResumeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/resumes").WithTags("Resumes");

        // Antiforgery is off because there is no cookie session to forge yet. Revisit when
        // GitHub sign-in adds one.
        group.MapPost("/", Upload).DisableAntiforgery().RequireRateLimiting(RateLimits.Uploads);
        group.MapPost("/text", Paste).RequireRateLimiting(RateLimits.Uploads);
        group.MapGet("/{id:guid}", Get).WithName("GetResume");

        return app;
    }

    private static async Task<Results<CreatedAtRoute<ResumeResponse>, ValidationProblem>> Upload(
        IFormFile file, PdfTextExtractor pdfs, DocxTextExtractor docs, AppDbContext db, CancellationToken ct)
    {
        if (file.Length == 0)
            return Invalid("file", "The file is empty.");
        if (file.Length > Limits.ResumeFileBytes)
            return Invalid("file", $"The file is larger than {Limits.ResumeFileBytes / (1024 * 1024)} MB.");

        ExtractedText extracted;
        try
        {
            // The file's first bytes say what it is; its name and declared type are the client's word.
            await using var stream = new MemoryStream();
            await file.CopyToAsync(stream, ct);
            stream.Position = 0;
            extracted = Kind(stream) switch
            {
                FileKind.Pdf => pdfs.Extract(stream),
                FileKind.Docx => docs.Extract(stream),
                _ => throw new ResumeReadException("The file is not a readable PDF or Word document (.docx)."),
            };
        }
        catch (ResumeReadException ex)
        {
            return Invalid("file", ex.Message);
        }

        if (extracted.Text.Length == 0)
        {
            return Invalid("file", extracted.PageCount > 0
                ? "The PDF has no selectable text. A scanned resume has to be exported as text first."
                : "The document has no text.");
        }

        return await Save(db, DisplayName(file.FileName), extracted, ct);
    }

    private static async Task<Results<CreatedAtRoute<ResumeResponse>, ValidationProblem>> Paste(
        PastedResumeRequest request, AppDbContext db, CancellationToken ct)
    {
        // Lines are kept as pasted, so the report can cite them; only the ends are trimmed.
        var lines = (request.Text ?? "").ReplaceLineEndings("\n").Split('\n').Select(line => line.TrimEnd());
        var text = string.Join('\n', lines).Trim();

        if (text.Length < Limits.ResumeTextMinLength)
            return Invalid("text", $"Paste at least {Limits.ResumeTextMinLength} characters of the resume.");
        if (text.Length > Limits.ResumeTextLength)
            return Invalid("text", $"The text is longer than {Limits.ResumeTextLengthShown} characters, which is too long for a resume.");

        return await Save(db, PastedName, new ExtractedText(text, PageCount: 0, IgnoredCharacters: 0), ct);
    }

    private static async Task<Results<CreatedAtRoute<ResumeResponse>, ValidationProblem>> Save(
        AppDbContext db, string fileName, ExtractedText extracted, CancellationToken ct)
    {
        var resume = new Resume
        {
            Id = Guid.CreateVersion7(),
            FileName = fileName,
            Text = extracted.Text,
            PageCount = extracted.PageCount,
            IgnoredCharacters = extracted.IgnoredCharacters,
            UploadedAt = Timestamp.Now(),
        };
        db.Resumes.Add(resume);
        await db.SaveChangesAsync(ct);

        return TypedResults.CreatedAtRoute(ResumeResponse.From(resume), "GetResume", new { id = resume.Id });
    }

    private static async Task<Results<Ok<ResumeResponse>, NotFound>> Get(Guid id, AppDbContext db, CancellationToken ct)
    {
        var resume = await db.Resumes.FindAsync([id], ct);
        return resume is null ? TypedResults.NotFound() : TypedResults.Ok(ResumeResponse.From(resume));
    }

    private enum FileKind { Unknown, Pdf, Docx }

    // A PDF starts with "%PDF-"; a .docx is a zip archive, which starts with "PK\x03\x04".
    // Whether the zip is a Word document is for the reader to find out.
    private static FileKind Kind(MemoryStream stream)
    {
        var head = stream.GetBuffer().AsSpan(0, (int)Math.Min(stream.Length, 5));
        if (head.StartsWith("%PDF-"u8)) return FileKind.Pdf;
        if (head.StartsWith("PK\u0003\u0004"u8)) return FileKind.Docx;
        return FileKind.Unknown;
    }

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    // The client-supplied name is only ever shown back to the user, never used as a path.
    private static string DisplayName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        return name.Length <= Limits.FileNameLength ? name : name[..Limits.FileNameLength];
    }
}
