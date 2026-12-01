using System.Text.Json;
using DataAnalysis.Application;
using DataAnalysis.Application.Services;
using DataAnalysis.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DataAnalysis.Api.Controllers;

/// <summary>
/// Dashboard data for a dataset. Reads the latest completed analysis, or a specific one via ?jobId=.
/// Section payloads are passed through exactly as produced by the Python module.
/// </summary>
[ApiController]
[Route("api/datasets/{datasetId:guid}/dashboard")]
[Authorize]
public class DashboardController(DashboardService dashboard) : ControllerBase
{
    /// <summary>All sections in one response.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Full(Guid datasetId, [FromQuery] Guid? jobId, CancellationToken ct) =>
        Ok(await dashboard.GetFullAsync(datasetId, jobId, ct));

    /// <summary>Total records, missing values, duplicate records.</summary>
    [HttpGet("overview")]
    public Task<ActionResult<JsonElement>> Overview(Guid datasetId, [FromQuery] Guid? jobId, CancellationToken ct) =>
        Section(datasetId, AnalysisResultType.Overview, jobId, ct);

    [HttpGet("summary")]
    public Task<ActionResult<JsonElement>> Summary(Guid datasetId, [FromQuery] Guid? jobId, CancellationToken ct) =>
        Section(datasetId, AnalysisResultType.StatisticalSummary, jobId, ct);

    [HttpGet("correlation")]
    public Task<ActionResult<JsonElement>> Correlation(Guid datasetId, [FromQuery] Guid? jobId, CancellationToken ct) =>
        Section(datasetId, AnalysisResultType.Correlation, jobId, ct);

    [HttpGet("distribution")]
    public Task<ActionResult<JsonElement>> Distribution(Guid datasetId, [FromQuery] Guid? jobId, CancellationToken ct) =>
        Section(datasetId, AnalysisResultType.Distribution, jobId, ct);

    [HttpGet("charts")]
    public Task<ActionResult<JsonElement>> Charts(Guid datasetId, [FromQuery] Guid? jobId, CancellationToken ct) =>
        Section(datasetId, AnalysisResultType.Charts, jobId, ct);

    private async Task<ActionResult<JsonElement>> Section(
        Guid datasetId, AnalysisResultType type, Guid? jobId, CancellationToken ct) =>
        Ok(await dashboard.GetSectionAsync(datasetId, type, jobId, ct));
}
