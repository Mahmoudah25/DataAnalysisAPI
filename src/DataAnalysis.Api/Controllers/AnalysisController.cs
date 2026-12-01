using DataAnalysis.Application;
using DataAnalysis.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DataAnalysis.Api.Controllers;

[ApiController]
[Authorize]
public class AnalysisController(AnalysisService analysis) : ControllerBase
{
    /// <summary>Start an analysis. Returns immediately; poll the job until Completed or Failed.</summary>
    [HttpPost("api/datasets/{datasetId:guid}/analyses")]
    [ProducesResponseType(typeof(AnalysisJobDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AnalysisJobDto>> Start(Guid datasetId, CancellationToken ct)
    {
        var job = await analysis.StartAsync(datasetId, ct);
        return AcceptedAtAction(nameof(GetJob), new { jobId = job.Id }, job);
    }

    /// <summary>Analysis history for a dataset, newest first.</summary>
    [HttpGet("api/datasets/{datasetId:guid}/analyses")]
    public async Task<ActionResult<List<AnalysisJobDto>>> History(Guid datasetId, CancellationToken ct) =>
        Ok(await analysis.HistoryAsync(datasetId, ct));

    /// <summary>Status of one analysis job (Pending, Running, Completed, Failed).</summary>
    [HttpGet("api/analyses/{jobId:guid}")]
    [ProducesResponseType(typeof(AnalysisJobDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnalysisJobDto>> GetJob(Guid jobId, CancellationToken ct) =>
        Ok(await analysis.GetJobAsync(jobId, ct));
}
