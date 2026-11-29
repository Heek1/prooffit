using System.Threading.Channels;
using ProofFit.Api.Data;
using ProofFit.Api.Domain;

namespace ProofFit.Api.Features.Usage;

/// <summary>
/// Where model calls are recorded. Adding a call never waits for the database: the call is
/// queued and <see cref="ModelCallWriter"/> stores it, so bookkeeping cannot slow down or
/// fail an analysis.
/// </summary>
public class ModelCallLog
{
    // Bounded so a database outage cannot grow the queue without limit; the oldest record
    // is the one given up, as the least useful.
    private readonly Channel<ModelCall> _queue = Channel.CreateBounded<ModelCall>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Add(ModelCall call) => _queue.Writer.TryWrite(call);

    internal ChannelReader<ModelCall> Reader => _queue.Reader;
}

/// <summary>Stores queued model calls in batches.</summary>
public sealed class ModelCallWriter(ModelCallLog log, IServiceScopeFactory scopes, ILogger<ModelCallWriter> logger) : BackgroundService
{
    private const int BatchSize = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<ModelCall>(BatchSize);
        while (await log.Reader.WaitToReadAsync(stoppingToken))
        {
            while (batch.Count < BatchSize && log.Reader.TryRead(out var call)) batch.Add(call);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.ModelCalls.AddRange(batch);
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The figures are a convenience; losing a batch is better than retrying forever.
                logger.LogWarning(ex, "Could not store {Count} model call records", batch.Count);
            }
            batch.Clear();
        }
    }
}
