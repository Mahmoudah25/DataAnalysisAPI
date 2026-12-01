using System.Threading.Channels;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Application.Services;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DataAnalysis.Infrastructure.Analysis;

/// <summary>In-process queue. Swap for a broker (RabbitMQ, Azure Service Bus) when scaling out.</summary>
public class AnalysisQueue : IAnalysisQueue
{
    private readonly Channel<Guid> _channel =
        Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(Guid jobId, CancellationToken ct = default) =>
        _channel.Writer.WriteAsync(jobId, ct);

    public IAsyncEnumerable<Guid> DequeueAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}

public class AnalysisWorker(
    AnalysisQueue queue,
    IServiceScopeFactory scopes,
    ILogger<AnalysisWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RecoverInterruptedJobsAsync(stoppingToken);

            await foreach (var jobId in queue.DequeueAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<AnalysisService>();
                    await service.ProcessAsync(jobId, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Unhandled error while processing analysis job {JobId}", jobId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // normal shutdown
        }
    }

    /// <summary>Jobs left Pending/Running by a previous process are re-queued on startup.</summary>
    private async Task RecoverInterruptedJobsAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        var stale = await db.AnalysisJobs
            .Where(j => j.Status == AnalysisStatus.Pending || j.Status == AnalysisStatus.Running)
            .OrderBy(j => j.CreatedAt)
            .ToListAsync(ct);

        foreach (var job in stale)
        {
            job.Status = AnalysisStatus.Pending;
            job.StartedAt = null;
        }
        await db.SaveChangesAsync(ct);

        foreach (var job in stale)
            await queue.EnqueueAsync(job.Id, ct);

        if (stale.Count > 0)
            logger.LogInformation("Re-queued {Count} interrupted analysis job(s)", stale.Count);
    }
}
