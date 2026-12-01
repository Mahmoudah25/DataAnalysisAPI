using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DataAnalysis.Application.Services;

public class AnalysisService(
    IAppDbContext db,
    DatasetAccess access,
    IAnalysisQueue queue,
    IFileStorage storage,
    IAnalysisClient client,
    ILogger<AnalysisService> logger)
{
    public async Task<AnalysisJobDto> StartAsync(Guid datasetId, CancellationToken ct)
    {
        var userId = access.RequireUserId();
        var dataset = await access.GetAccessibleAsync(datasetId, ct);

        var active = await db.AnalysisJobs.AnyAsync(j =>
            j.DatasetId == dataset.Id &&
            (j.Status == AnalysisStatus.Pending || j.Status == AnalysisStatus.Running), ct);
        if (active)
            throw new ConflictException("An analysis is already in progress for this dataset.");

        var job = new AnalysisJob { DatasetId = dataset.Id, RequestedById = userId };
        db.AnalysisJobs.Add(job);
        await db.SaveChangesAsync(ct);

        await queue.EnqueueAsync(job.Id, ct);
        return ToDto(job);
    }

    public async Task<List<AnalysisJobDto>> HistoryAsync(Guid datasetId, CancellationToken ct)
    {
        await access.GetAccessibleAsync(datasetId, ct);
        var jobs = await db.AnalysisJobs.AsNoTracking()
            .Where(j => j.DatasetId == datasetId)
            .OrderByDescending(j => j.CreatedAt)
            .ToListAsync(ct);
        return jobs.Select(ToDto).ToList();
    }

    public async Task<AnalysisJobDto> GetJobAsync(Guid jobId, CancellationToken ct)
    {
        var job = await db.AnalysisJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct)
                  ?? throw new NotFoundException("Analysis job not found.");
        await access.GetAccessibleAsync(job.DatasetId, ct); // ownership check
        return ToDto(job);
    }

    /// <summary>
    /// Runs one job end to end. Called by the background worker (no HTTP user context).
    /// </summary>
    public async Task ProcessAsync(Guid jobId, CancellationToken ct)
    {
        var job = await db.AnalysisJobs.Include(j => j.Dataset).FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null || job.Status != AnalysisStatus.Pending) return;

        job.Status = AnalysisStatus.Running;
        job.StartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        try
        {
            if (job.Dataset is null)
                throw new InvalidOperationException("Dataset no longer exists.");

            await using var stream = storage.Open(job.Dataset.StoredFileName);
            var results = await client.AnalyzeAsync(stream, job.Dataset.OriginalFileName, job.DatasetId, ct);

            foreach (var (type, json) in results)
                db.AnalysisResults.Add(new AnalysisResult { JobId = job.Id, Type = type, JsonData = json });

            job.Status = AnalysisStatus.Completed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Analysis job {JobId} failed", jobId);
            job.Status = AnalysisStatus.Failed;
            job.Error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
        }

        job.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static AnalysisJobDto ToDto(AnalysisJob j) =>
        new(j.Id, j.DatasetId, j.Status.ToString(), j.Error, j.CreatedAt, j.StartedAt, j.CompletedAt);
}
