using System.IO.Compression;
using System.Text;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;

namespace DataAnalysis.Infrastructure.Files;

/// <summary>
/// Structural validation only: extension, content signature and basic shape.
/// Supported: .csv (UTF-8 text) and .xlsx. Legacy .xls is not supported.
/// </summary>
public class FileValidator : IFileValidator
{
    private static readonly byte[] ZipSignature = { 0x50, 0x4B, 0x03, 0x04 };
    private const long MaxUncompressedXlsxBytes = 1L * 1024 * 1024 * 1024;

    public Task<FileValidationResult> ValidateAsync(Stream content, string fileName, CancellationToken ct)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        content.Position = 0;

        var result = extension switch
        {
            ".csv" => ValidateCsv(content),
            ".xlsx" => ValidateXlsx(content),
            _ => FileValidationResult.Fail("Only .csv and .xlsx files are supported.")
        };

        content.Position = 0;
        return Task.FromResult(result);
    }

    private static FileValidationResult ValidateCsv(Stream content)
    {
        var probe = new byte[4096];
        var read = content.Read(probe, 0, probe.Length);
        if (read == 0)
            return FileValidationResult.Fail("The CSV file is empty.");
        if (Array.IndexOf(probe, (byte)0, 0, read) >= 0)
            return FileValidationResult.Fail("The file looks binary or is not UTF-8 encoded text.");

        content.Position = 0;
        using var reader = new StreamReader(content, new UTF8Encoding(false), true, 4096, leaveOpen: true);

        var nonEmptyLines = 0;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (++nonEmptyLines >= 2) break;
        }

        return nonEmptyLines >= 2
            ? FileValidationResult.Ok(DatasetFileType.Csv)
            : FileValidationResult.Fail("The CSV must contain a header row and at least one data row.");
    }

    private static FileValidationResult ValidateXlsx(Stream content)
    {
        var header = new byte[4];
        var read = content.Read(header, 0, header.Length);
        if (read < header.Length || !header.SequenceEqual(ZipSignature))
            return FileValidationResult.Fail("The file is not a valid Excel (.xlsx) workbook.");

        content.Position = 0;
        try
        {
            using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (!names.Contains("[Content_Types].xml") || !names.Contains("xl/workbook.xml"))
                return FileValidationResult.Fail("The file is not a valid Excel (.xlsx) workbook.");
            if (!names.Any(n => n.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase)
                                && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
                return FileValidationResult.Fail("The workbook contains no worksheets.");
            if (zip.Entries.Sum(e => e.Length) > MaxUncompressedXlsxBytes)
                return FileValidationResult.Fail("The workbook's uncompressed content is too large.");
        }
        catch (InvalidDataException)
        {
            return FileValidationResult.Fail("The Excel file is corrupted.");
        }

        return FileValidationResult.Ok(DatasetFileType.Excel);
    }
}
