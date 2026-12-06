using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;
using ProofFit.Api.Features.Llm;

namespace ProofFit.Api.Features.Analyses.Suggestions;

/// <summary>
/// Suggests, for a requirement the report does not show as proven, how one existing resume line
/// could show it plainly. Nothing is stored: the suggestion is advice for the candidate to use
/// only if it is true.
/// </summary>
public static class SuggestionEndpoint
{
    public static IEndpointRouteBuilder MapSuggestionEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/analyses/{id:guid}/requirements/{requirementId}/suggestion", Suggest)
            .WithTags("Analyses")
            .RequireRateLimiting(RateLimits.Analyses);
        return app;
    }

    private static async Task<Results<Ok<LineSuggestion>, NotFound, ValidationProblem, ProblemHttpResult>> Suggest(
        Guid id, string requirementId, AppDbContext db, IOptions<LlmOptions> options, IServiceProvider services, CancellationToken ct)
    {
        var analysis = await db.Analyses.AsNoTracking().Include(a => a.Resume).SingleOrDefaultAsync(a => a.Id == id, ct);
        var requirement = analysis?.Result?.Requirements.FirstOrDefault(r => r.Id == requirementId);
        if (analysis is null || requirement is null) return TypedResults.NotFound();

        if (requirement.Status == MatchStatus.Confirmed)
            return Invalid("This requirement is already proven.");
        if (!options.Value.IsConfigured)
            return Invalid("Suggestions need a language model, and this server has none configured.");

        try
        {
            var suggester = new LineSuggester(services.GetRequiredService<ILlmClient>());
            return TypedResults.Ok(await suggester.SuggestAsync(requirement, new NumberedText(analysis.Resume.Text), ct));
        }
        catch (LlmUnavailableException)
        {
            return TypedResults.Problem(title: "The language model is unavailable right now. Try again later.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static ValidationProblem Invalid(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["requirementId"] = [message] });
}
