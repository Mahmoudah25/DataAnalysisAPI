using DataAnalysis.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace DataAnalysis.Infrastructure.Files;

public class StorageOptions
{
    public string RootPath { get; set; } = "uploads";
}

public class LocalFileStorage : IFileStorage
{
    private readonly string _root;

    public LocalFileStorage(IOptions<StorageOptions> options)
    {
        _root = Path.GetFullPath(options.Value.RootPath).TrimEnd(Path.DirectorySeparatorChar);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct)
    {
        var name = $"{Guid.NewGuid():N}{extension}";
        await using var fs = new FileStream(
            Resolve(name), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(fs, ct);
        return name;
    }

    public Stream Open(string storedName) =>
        new FileStream(Resolve(storedName), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);

    public void Delete(string storedName)
    {
        var path = Resolve(storedName);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Guards against path traversal: the result must stay inside the storage root.</summary>
    private string Resolve(string name)
    {
        var full = Path.GetFullPath(Path.Combine(_root, name));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid storage path.");
        return full;
    }
}
