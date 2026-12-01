using System.Text.Json;

namespace DataAnalysis.Application;

public record RegisterRequest(string Email, string FullName, string Password);
public record LoginRequest(string Email, string Password);
public record UserDto(Guid Id, string Email, string FullName, string Role);
public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);
public record ChangeRoleRequest(string Role);

public record DatasetDto(Guid Id, string FileName, string FileType, long SizeBytes, DateTime UploadedAt);

public record AnalysisJobDto(
    Guid Id,
    Guid DatasetId,
    string Status,
    string? Error,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt);

public record DashboardDto(
    Guid JobId,
    Guid DatasetId,
    DateTime? CompletedAt,
    Dictionary<string, JsonElement> Sections);
