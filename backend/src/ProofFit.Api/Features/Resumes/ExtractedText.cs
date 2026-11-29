namespace ProofFit.Api.Features.Resumes;

/// <summary>The text read from a resume file.</summary>
/// <param name="PageCount">Pages of a PDF; 0 for formats without pages of their own.</param>
/// <param name="IgnoredCharacters">Characters left out because no reader could see them.</param>
public record ExtractedText(string Text, int PageCount, int IgnoredCharacters);

/// <summary>The file could not be read as a resume; the message says why and is shown to the user.</summary>
public class ResumeReadException(string message, Exception? inner = null) : Exception(message, inner);
