using System.Net.Http.Headers;
using System.Net.Http.Json;
using DataAnalysis.Application;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using DataAnalysis.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DataAnalysis.Tests;

public class FakeAnalysisClient : IAnalysisClient
{
    public bool Fail { get; set; }

    public Task<IReadOnlyDictionary<AnalysisResultType, string>> AnalyzeAsync(
        Stream file, string fileName, Guid datasetId, CancellationToken ct)
    {
        if (Fail) throw new InvalidOperationException("analysis exploded");

        IReadOnlyDictionary<AnalysisResultType, string> results = new Dictionary<AnalysisResultType, string>
        {
            [AnalysisResultType.Overview] = """{"totalRecords":3,"missingValues":1,"duplicateRecords":0}""",
            [AnalysisResultType.StatisticalSummary] = """{"age":{"mean":30.5,"std":2.1}}""",
            [AnalysisResultType.Correlation] = """{"matrix":[[1,0.4],[0.4,1]]}""",
            [AnalysisResultType.Distribution] = """{"age":{"bins":[10,20],"counts":[1,2]}}""",
            [AnalysisResultType.Charts] = """{"bar":[{"label":"a","value":1}]}"""
        };
        return Task.FromResult(results);
    }
}

/// <summary>Runs the real API with an in-memory database and a fake Python module.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly string _storagePath = Path.Combine(Path.GetTempPath(), "da-tests-" + Guid.NewGuid().ToString("N"));

    public FakeAnalysisClient Analysis { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:RootPath"] = _storagePath }));

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_dbName));

            services.RemoveAll<IAnalysisClient>();
            services.AddSingleton<IAnalysisClient>(Analysis);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { if (Directory.Exists(_storagePath)) Directory.Delete(_storagePath, true); }
        catch (IOException) { /* best effort */ }
    }
}

public static class TestHelpers
{
    public const string AdminEmail = "admin@dev.local";
    public const string AdminPassword = "Admin#12345";
    public const string Password = "Passw0rd!";

    public static string NewEmail() => $"{Guid.NewGuid():N}@test.local";

    public static async Task<AuthResponse> RegisterAsync(HttpClient client, string? email = null)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email ?? NewEmail(), "Test User", Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    public static async Task<HttpClient> AuthenticatedClientAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var auth = await RegisterAsync(client);
        Authorize(client, auth.Token);
        return client;
    }

    public static async Task<HttpClient> AdminClientAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, AdminPassword));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        Authorize(client, auth.Token);
        return client;
    }

    public static void Authorize(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public static MultipartFormDataContent FileForm(string fileName, byte[] bytes)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        return form;
    }

    public static byte[] SampleCsv() =>
        System.Text.Encoding.UTF8.GetBytes("name,age\nann,30\nbob,31\ncat,\n");

    public static async Task<DatasetDto> UploadCsvAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/datasets", FileForm("sample.csv", SampleCsv()));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DatasetDto>())!;
    }

    public static async Task<AnalysisJobDto> WaitForJobAsync(HttpClient client, Guid jobId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var job = (await client.GetFromJsonAsync<AnalysisJobDto>($"/api/analyses/{jobId}"))!;
            if (job.Status is "Completed" or "Failed") return job;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Job {jobId} still {job.Status} after 15s.");
            await Task.Delay(50);
        }
    }
}
