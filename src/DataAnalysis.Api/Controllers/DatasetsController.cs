using DataAnalysis.Application;
using DataAnalysis.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DataAnalysis.Api.Controllers;

public class UploadDatasetRequest
{
    /// <summary>CSV (.csv, UTF-8) or Excel (.xlsx) file.</summary>
    public IFormFile File { get; set; } = null!;
}

[ApiController]
[Route("api/datasets")]
[Authorize]
public class DatasetsController(DatasetService datasets) : ControllerBase
{
    // Hard transport ceiling; the effective limit is Upload:MaxFileSizeBytes (enforced in the service).
    private const long MaxRequestBytes = 104_857_600;

    /// <summary>Upload a CSV or Excel file. Content is validated before it is stored.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType(typeof(DatasetDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DatasetDto>> Upload([FromForm] UploadDatasetRequest request, CancellationToken ct)
    {
        await using var stream = request.File.OpenReadStream();
        var dataset = await datasets.UploadAsync(stream, request.File.FileName, request.File.Length, ct);
        return CreatedAtAction(nameof(Get), new { id = dataset.Id }, dataset);
    }

    /// <summary>List the caller's datasets (admins see all).</summary>
    [HttpGet]
    public async Task<ActionResult<List<DatasetDto>>> List(CancellationToken ct) =>
        Ok(await datasets.ListAsync(ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(DatasetDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DatasetDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await datasets.GetAsync(id, ct));

    /// <summary>Delete a dataset together with its file, analysis history and results.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await datasets.DeleteAsync(id, ct);
        return NoContent();
    }
}
