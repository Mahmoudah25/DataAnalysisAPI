using System.Net.Http.Headers;
using System.Text.Json;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.Extensions.Options;

namespace DataAnalysis.Infrastructure.Analysis;

public class AnalysisClientOptions
{
    public string BaseUrl { get; set; } = "http://localhost:8000";
    public string AnalyzePath { get; set; } = "/analyze";
    public int TimeoutSeconds { get; set; } = 300;
    public string? ApiKey { get; set; }
}

/// <summary>
/// HTTP contract with the Python module:
///   POST {BaseUrl}{AnalyzePath}  (multipart/form-data: file, datasetId)
///   200 -> JSON object with any of: overview, statisticalSummary, correlation, distribution, charts.
/// Each section is stored verbatim, so the Python output shape can evolve without schema changes.
/// </summary>
public class PythonAnalysisClient(HttpClient http, IOptions<AnalysisClientOptions> options) : IAnalysisClient
{
    private static readonly (AnalysisResultType Type, string Key)[] Sections =
    {
        (AnalysisResultType.Overview, "overview"),
        (AnalysisResultType.StatisticalSummary, "statisticalSummary"),
        (AnalysisResultType.Correlation, "correlation"),
        (AnalysisResultType.Distribution, "distribution"),
        (AnalysisResultType.Charts, "charts")
    };

    public async Task<IReadOnlyDictionary<AnalysisResultType, string>> AnalyzeAsync(
        Stream file, string fileName, Guid datasetId, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        var fileContent = new StreamContent(file);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(fileContent, "file", fileName);
        form.Add(new StringContent(datasetId.ToString()), "datasetId");

        using var response = await http.PostAsync(options.Value.AnalyzePath, form, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            var snippet = body.Length > 500 ? body[..500] : body;
            throw new InvalidOperationException(
                $"Analysis service returned {(int)response.StatusCode}: {snippet}");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Analysis service returned invalid JSON.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("Analysis service response must be a JSON object.");

            var results = new Dictionary<AnalysisResultType, string>();
            foreach (var (type, key) in Sections)
            {
                if (document.RootElement.TryGetProperty(key, out var element) &&
                    element.ValueKind != JsonValueKind.Null)
                    results[type] = element.GetRawText();
            }

            if (results.Count == 0)
                throw new InvalidOperationException(
                    "Analysis service response contained none of the expected sections.");
            return results;
        }
    }
}
