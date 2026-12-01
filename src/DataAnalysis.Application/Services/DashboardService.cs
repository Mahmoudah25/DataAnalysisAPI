using System.Text.Json;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;

namespace DataAnalysis.Application.Services;

/// <summary>
/// Dashboard endpoints only read stored analysis output; no computation happens in .NET.
/// </summary>
public class DashboardService(IAppDbContext db, DatasetAccess access)
{
    public async Task<JsonElement> GetSectionAsync(
        Guid datasetId, AnalysisResultType type, Guid? jobId, CancellationToken ct)
    {
        var job = await ResolveJobAsync(datasetId, jobId, ct);
        var json = await db.AnalysisResults.AsNoTracking()
            .Where(r => r.JobId == job.Id && r.Type == type)
            .Select(r => r.JsonData)
            .FirstOrDefaultAsync(ct);

        if (json is null)
            throw new NotFoundException($"No '{type}' result is available for this analysis.");
        return JsonHelper.Parse(json);
    }

    public async Task<DashboardDto> GetFullAsync(Guid datasetId, Guid? jobId, CancellationToken ct)
    {
        var job = await ResolveJobAsync(datasetId, jobId, ct);
        var results = await db.AnalysisResults.AsNoTracking()
            .Where(r => r.JobId == job.Id)
            .ToListAsync(ct);

        var sections = results.ToDictionary(
            r => JsonHelper.CamelCase(r.Type.ToString()),
            r => JsonHelper.Parse(r.JsonData));

        return new DashboardDto(job.Id, datasetId, job.CompletedAt, sections);
    }

    private async Task<AnalysisJob> ResolveJobAsync(Guid datasetId, Guid? jobId, CancellationToken ct)
    {
        await access.GetAccessibleAsync(datasetId, ct);

        var query = db.AnalysisJobs.AsNoTracking()
            .Where(j => j.DatasetId == datasetId && j.Status == AnalysisStatus.Completed);

        if (jobId is not null)
            query = query.Where(j => j.Id == jobId);

        var job = await query.OrderByDescending(j => j.CompletedAt).FirstOrDefaultAsync(ct);
        if (job is null)
            throw new NotFoundException(jobId is null
                ? "No completed analysis exists for this dataset. Start one first."
                : "Completed analysis not found for this dataset.");
        return job;
    }
}
