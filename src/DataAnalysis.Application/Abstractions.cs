using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;

namespace DataAnalysis.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<Dataset> Datasets { get; }
    DbSet<AnalysisJob> AnalysisJobs { get; }
    DbSet<AnalysisResult> AnalysisResults { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public record TokenResult(string Token, DateTime ExpiresAt);

public interface ITokenService
{
    TokenResult CreateToken(User user);
}

public interface ICurrentUser
{
    Guid? UserId { get; }
    bool IsAdmin { get; }
}

public interface IFileStorage
{
    /// <summary>Stores the content and returns the generated stored file name.</summary>
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct);
    Stream Open(string storedName);
    void Delete(string storedName);
}

public record FileValidationResult(bool IsValid, string? Error, DatasetFileType? FileType)
{
    public static FileValidationResult Ok(DatasetFileType type) => new(true, null, type);
    public static FileValidationResult Fail(string error) => new(false, error, null);
}

public interface IFileValidator
{
    /// <summary>Validates extension, signature and basic structure. The stream must be seekable.</summary>
    Task<FileValidationResult> ValidateAsync(Stream content, string fileName, CancellationToken ct);
}

/// <summary>
/// Contract with the Python analysis module. Returns one raw JSON string per result type.
/// </summary>
public interface IAnalysisClient
{
    Task<IReadOnlyDictionary<AnalysisResultType, string>> AnalyzeAsync(
        Stream file, string fileName, Guid datasetId, CancellationToken ct);
}

public interface IAnalysisQueue
{
    ValueTask EnqueueAsync(Guid jobId, CancellationToken ct = default);
}
