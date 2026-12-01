using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DataAnalysis.Application.Services;

public class DatasetService(
    IAppDbContext db,
    DatasetAccess access,
    IFileStorage storage,
    IFileValidator validator,
    IOptions<UploadOptions> options)
{
    public async Task<DatasetDto> UploadAsync(Stream content, string fileName, long length, CancellationToken ct)
    {
        var userId = access.RequireUserId();

        if (length <= 0)
            throw new BadRequestException("The uploaded file is empty.");
        if (length > options.Value.MaxFileSizeBytes)
            throw new BadRequestException(
                $"File exceeds the maximum size of {options.Value.MaxFileSizeBytes / (1024 * 1024)} MB.");
        if (!content.CanSeek)
            throw new BadRequestException("Unsupported upload stream.");

        var safeName = Path.GetFileName(fileName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(safeName))
            throw new BadRequestException("A file name is required.");

        var validation = await validator.ValidateAsync(content, safeName, ct);
        if (!validation.IsValid || validation.FileType is null)
            throw new BadRequestException(validation.Error ?? "Invalid file.");

        content.Position = 0;
        var storedName = await storage.SaveAsync(content, Path.GetExtension(safeName).ToLowerInvariant(), ct);

        var dataset = new Dataset
        {
            OwnerId = userId,
            OriginalFileName = safeName,
            StoredFileName = storedName,
            FileType = validation.FileType.Value,
            SizeBytes = length
        };

        try
        {
            db.Datasets.Add(dataset);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            storage.Delete(storedName);
            throw;
        }

        return ToDto(dataset);
    }

    public async Task<List<DatasetDto>> ListAsync(CancellationToken ct)
    {
        var userId = access.RequireUserId();
        var query = db.Datasets.AsNoTracking();
        if (!access.IsAdmin) query = query.Where(d => d.OwnerId == userId);

        var items = await query.OrderByDescending(d => d.UploadedAt).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<DatasetDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await access.GetAccessibleAsync(id, ct));

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var dataset = await access.GetAccessibleAsync(id, ct);
        var storedName = dataset.StoredFileName;

        db.Datasets.Remove(dataset); // cascades to jobs and results
        await db.SaveChangesAsync(ct);
        storage.Delete(storedName);
    }

    private static DatasetDto ToDto(Dataset d) =>
        new(d.Id, d.OriginalFileName, d.FileType.ToString(), d.SizeBytes, d.UploadedAt);
}
