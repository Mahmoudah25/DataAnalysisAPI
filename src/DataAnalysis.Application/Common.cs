using System.Text.Json;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;

namespace DataAnalysis.Application;

public abstract class AppException : Exception
{
    protected AppException(string message) : base(message) { }
}

public class NotFoundException(string message) : AppException(message);
public class BadRequestException(string message) : AppException(message);
public class ConflictException(string message) : AppException(message);
public class UnauthorizedException(string message) : AppException(message);
public class ForbiddenException(string message) : AppException(message);

public class UploadOptions
{
    public long MaxFileSizeBytes { get; set; } = 50L * 1024 * 1024;
}

/// <summary>Shared ownership checks. A dataset the caller does not own is reported as not found.</summary>
public class DatasetAccess(IAppDbContext db, ICurrentUser currentUser)
{
    public Guid RequireUserId() =>
        currentUser.UserId ?? throw new UnauthorizedException("Authentication required.");

    public bool IsAdmin => currentUser.IsAdmin;

    public async Task<Dataset> GetAccessibleAsync(Guid datasetId, CancellationToken ct)
    {
        var userId = RequireUserId();
        var dataset = await db.Datasets.FirstOrDefaultAsync(d => d.Id == datasetId, ct);
        if (dataset is null || (dataset.OwnerId != userId && !currentUser.IsAdmin))
            throw new NotFoundException("Dataset not found.");
        return dataset;
    }
}

public static class JsonHelper
{
    public static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    public static string CamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
