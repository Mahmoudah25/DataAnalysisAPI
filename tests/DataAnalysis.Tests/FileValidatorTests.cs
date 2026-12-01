using System.IO.Compression;
using System.Text;
using DataAnalysis.Domain;
using DataAnalysis.Infrastructure.Files;

namespace DataAnalysis.Tests;

public class FileValidatorTests
{
    private readonly FileValidator _validator = new();

    private static MemoryStream Text(string content) => new(Encoding.UTF8.GetBytes(content));

    private static MemoryStream Zip(params string[] entries)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("<x/>");
            }
        }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Valid_csv_passes()
    {
        var result = await _validator.ValidateAsync(Text("a,b\n1,2\n"), "data.csv", default);
        Assert.True(result.IsValid);
        Assert.Equal(DatasetFileType.Csv, result.FileType);
    }

    [Fact]
    public async Task Csv_with_only_header_fails()
    {
        var result = await _validator.ValidateAsync(Text("a,b\n"), "data.csv", default);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Binary_content_named_csv_fails()
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 0, 0, 5, 6 });
        var result = await _validator.ValidateAsync(stream, "data.csv", default);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Unsupported_extension_fails()
    {
        var result = await _validator.ValidateAsync(Text("a,b\n1,2\n"), "data.json", default);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Minimal_xlsx_structure_passes()
    {
        using var stream = Zip("[Content_Types].xml", "xl/workbook.xml", "xl/worksheets/sheet1.xml");
        var result = await _validator.ValidateAsync(stream, "book.xlsx", default);
        Assert.True(result.IsValid);
        Assert.Equal(DatasetFileType.Excel, result.FileType);
    }

    [Fact]
    public async Task Zip_without_workbook_fails()
    {
        using var stream = Zip("readme.txt");
        var result = await _validator.ValidateAsync(stream, "book.xlsx", default);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Xlsx_without_worksheets_fails()
    {
        using var stream = Zip("[Content_Types].xml", "xl/workbook.xml");
        var result = await _validator.ValidateAsync(stream, "book.xlsx", default);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Text_renamed_to_xlsx_fails()
    {
        var result = await _validator.ValidateAsync(Text("a,b\n1,2\n"), "book.xlsx", default);
        Assert.False(result.IsValid);
    }
}
