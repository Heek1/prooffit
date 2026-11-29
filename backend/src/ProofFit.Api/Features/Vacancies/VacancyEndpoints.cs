using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Vacancies;

public class CreateVacancyRequest
{
    // Normalising in the setters means the length rules below judge the text that gets
    // stored, not the padding around it.
    [Required, StringLength(Limits.VacancyTitleLength)]
    public string Title { get; set => field = value?.Trim() ?? ""; } = "";

    // Line endings become "\n" so that line numbers, which evidence is cited by, mean the
    // same thing here and in the browser.
    [Required, StringLength(Limits.VacancyTextMaxLength, MinimumLength = Limits.VacancyTextMinLength)]
    public string Text { get; set => field = value?.ReplaceLineEndings("\n").Trim() ?? ""; } = "";
}

public record VacancyResponse(Guid Id, string Title, string Text, DateTimeOffset CreatedAt)
{
    public static VacancyResponse From(Vacancy vacancy) =>
        new(vacancy.Id, vacancy.Title, vacancy.Text, vacancy.CreatedAt);
}

public record VacancyUrlRequest(string? Url);

/// <param name="Truncated">True when the page held more text than a vacancy may have and the end was cut.</param>
public record VacancyDraftResponse(string Title, string Text, bool Truncated);

public static class VacancyEndpoints
{
    public static IEndpointRouteBuilder MapVacancyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/vacancies").WithTags("Vacancies");

        group.MapPost("/", Create).RequireRateLimiting(RateLimits.Uploads);
        group.MapPost("/from-url", FromUrl).RequireRateLimiting(RateLimits.Uploads);
        group.MapGet("/{id:guid}", Get).WithName("GetVacancy");

        return app;
    }

    // Reads a posting from a link into a draft. Nothing is stored: the visitor checks and
    // edits the text, and it is saved with the comparison like a pasted one.
    private static async Task<Results<Ok<VacancyDraftResponse>, ValidationProblem>> FromUrl(
        VacancyUrlRequest request, VacancyPageFetcher fetcher, CancellationToken ct)
    {
        VacancyDraft draft;
        try
        {
            draft = VacancyPageReader.Read(await fetcher.FetchAsync(request.Url ?? "", ct));
        }
        catch (VacancyFetchException ex)
        {
            return Invalid(ex.Message);
        }

        if (draft.Text.Length < Limits.VacancyTextMinLength)
            return Invalid("No vacancy text was found on the page. Some sites show it only to a signed-in browser: copy the text and paste it instead.");

        return TypedResults.Ok(new VacancyDraftResponse(draft.Title, draft.Text, draft.Truncated));
    }

    private static ValidationProblem Invalid(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["url"] = [message] });

    // The request is validated against its data annotations before this runs (AddValidation).
    private static async Task<CreatedAtRoute<VacancyResponse>> Create(
        CreateVacancyRequest request, AppDbContext db, CancellationToken ct)
    {
        var vacancy = new Vacancy
        {
            Id = Guid.CreateVersion7(),
            Title = request.Title,
            Text = request.Text,
            CreatedAt = Timestamp.Now(),
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync(ct);

        return TypedResults.CreatedAtRoute(VacancyResponse.From(vacancy), "GetVacancy", new { id = vacancy.Id });
    }

    private static async Task<Results<Ok<VacancyResponse>, NotFound>> Get(Guid id, AppDbContext db, CancellationToken ct)
    {
        var vacancy = await db.Vacancies.FindAsync([id], ct);
        return vacancy is null ? TypedResults.NotFound() : TypedResults.Ok(VacancyResponse.From(vacancy));
    }
}
