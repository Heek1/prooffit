using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using ProofFit.Api;
using ProofFit.Api.Data;
using ProofFit.Api.Features.Analyses;
using ProofFit.Api.Features.Analyses.Matching;
using ProofFit.Api.Features.Analyses.Suggestions;
using ProofFit.Api.Features.GitHub;
using ProofFit.Api.Features.Llm;
using ProofFit.Api.Features.Resumes;
using ProofFit.Api.Features.Usage;
using ProofFit.Api.Features.Vacancies;

var builder = WebApplication.CreateBuilder(args);

builder.AddTelemetry();

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    ApiJson.Configure(options.SerializerOptions);
    // Numbers are numbers on the wire, so the OpenAPI document, and the frontend types made
    // from it, say "number" rather than "number or string".
    options.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
});

// The connection string is read when the context is first resolved rather than here, so
// configuration added after this point (integration tests, container env) still applies.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseNpgsql(PostgresConnection.Normalise(
        services.GetRequiredService<IConfiguration>().GetConnectionString("Default"))));

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

builder.Services.AddSingleton<PdfTextExtractor>();
builder.Services.AddSingleton<DocxTextExtractor>();

// Vacancy links are fetched only from the public internet (see PublicOnlyHandler), without
// retries: a visitor's link is tried once.
builder.Services.AddHttpClient<VacancyPageFetcher>(client =>
    {
        client.Timeout = VacancyPageFetcher.TimeLimit + TimeSpan.FromSeconds(5);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; ProofFit vacancy reader)");
    })
    .ConfigurePrimaryHttpMessageHandler(PublicOnlyHandler.Create);

// The model is called through its own HttpClient. Its timeouts are long because one call
// reads a whole resume and vacancy, and the sampling window must cover two attempts.
builder.Services.AddOptions<LlmOptions>().BindConfiguration("Llm");
builder.Services.AddHttpClient<GeminiClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
    .AddStandardResilienceHandler(resilience =>
    {
        resilience.Retry.MaxRetryAttempts = 2;
        resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(60);
        resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);
        resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(150);
    });
// A second provider, OpenAI or anything that speaks its API (Ollama, a gateway). A local
// model can be slow, so one attempt may take longer than Gemini's.
builder.Services.AddHttpClient<OpenAiCompatibleClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
    .AddStandardResilienceHandler(resilience =>
    {
        resilience.Retry.MaxRetryAttempts = 1;
        resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(120);
        resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(240);
        resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(250);
    });
// Gemini first when it has a key, then the second provider when one is set.
builder.Services.AddScoped<ILlmClient>(services =>
{
    var options = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<LlmOptions>>().Value;
    var models = new List<ILlmClient>();
    if (options.UsesGemini) models.Add(services.GetRequiredService<GeminiClient>());
    if (options.Fallback.IsConfigured) models.Add(services.GetRequiredService<OpenAiCompatibleClient>());
    // Resolved only when a model is configured; Gemini stands in should that ever change.
    if (models.Count == 0) return services.GetRequiredService<GeminiClient>();
    return models.Count == 1 ? models[0] : new ChainedLlmClient(models, services.GetRequiredService<ILogger<ChainedLlmClient>>());
});
builder.Services.AddScoped(services => new LlmUsageRecorder(services.GetRequiredService<ModelCallLog>()));

// Every model call, kept for 30 days without any document content, for the usage page.
builder.Services.AddOptions<UsageOptions>().BindConfiguration("Usage");
builder.Services.AddSingleton<ModelCallLog>();
builder.Services.AddHostedService<ModelCallWriter>();

// Analyses use the model when one is configured and the keyword engine otherwise. The
// choice is made when an analysis runs, so configuration added later still applies.
builder.Services.AddSingleton<KeywordRequirementExtractor>();
builder.Services.AddSingleton<KeywordRequirementMatcher>();
builder.Services.AddScoped<LlmRequirementExtractor>();
builder.Services.AddScoped<LlmRequirementMatcher>();
builder.Services.AddScoped<IRequirementExtractor>(services => UsesModel(services)
    ? services.GetRequiredService<LlmRequirementExtractor>()
    : services.GetRequiredService<KeywordRequirementExtractor>());
builder.Services.AddScoped<IRequirementMatcher>(services => UsesModel(services)
    ? services.GetRequiredService<LlmRequirementMatcher>()
    : services.GetRequiredService<KeywordRequirementMatcher>());
builder.Services.AddScoped<AnalysisRunner>();

// Comparisons and their documents are deleted a day after they are made.
builder.Services.AddOptions<RetentionOptions>().BindConfiguration("Retention");
builder.Services.AddScoped<RetentionCleaner>();
builder.Services.AddHostedService<RetentionWorker>();
builder.Services.AddSingleton<AnalysisQueue>();
builder.Services.AddScoped<AnalysisLeases>();
builder.Services.AddHostedService<AnalysisWorker>();

builder.Services.AddOptions<GitHubOptions>().BindConfiguration("GitHub");
builder.Services.AddHttpClient<GitHubClient>(client =>
    {
        // GitHub rejects requests that do not say who is asking.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ProofFit");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    })
    .AddStandardResilienceHandler();
builder.Services.AddScoped<GitHubScanner>();
builder.Services.AddScoped<IGitHubEvidenceSource, GitHubEvidenceSource>();

builder.Services.AddClientRateLimits();

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.UseForwardedHeaders();
app.UseSecurityHeaders();

// HTTPS is enforced by the host in front of the API; this tells browsers to keep using it.
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// live: the process is up. ready: it can also reach the database.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapResumeEndpoints();
app.MapVacancyEndpoints();
app.MapAnalysisEndpoints();
app.MapRerunEndpoint();
app.MapSuggestionEndpoint();
app.MapUsageEndpoints();

app.Run();

static bool UsesModel(IServiceProvider services) =>
    services.GetRequiredService<Microsoft.Extensions.Options.IOptions<LlmOptions>>().Value.IsConfigured;
