namespace Binaye.Api.Services;

/// <summary>
/// Saves receipt photos in a folder outside wwwroot (TDD §6.3), so they can't be opened by URL:
/// the only way to a receipt is GET /api/expenses/{id}/receipt, which checks the caller first.
/// </summary>
public class ReceiptStorage(IConfiguration configuration, IWebHostEnvironment environment)
{
    public const int MaxBytes = 5 * 1024 * 1024;

    // The first bytes of a file reveal its real type, whatever its name says ("magic bytes").
    private static readonly byte[] JpgSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // Path.Combine keeps an absolute setting (/home/data/receipts on Azure) as it is.
    private string Folder => Path.Combine(environment.ContentRootPath,
        configuration["Storage:ReceiptsPath"] ?? "App_Data/receipts");

    /// <summary>".jpg" or ".png" according to the file's content, or null if it is neither.</summary>
    public static string? DetectExtension(ReadOnlySpan<byte> content) =>
        content.StartsWith(JpgSignature) ? ".jpg"
        : content.StartsWith(PngSignature) ? ".png"
        : null;

    /// <summary>Saves the photo under a random name and returns that name. The uploaded name is never used.</summary>
    public async Task<string> SaveAsync(byte[] content, string extension)
    {
        Directory.CreateDirectory(Folder);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(Folder, fileName), content);
        return fileName;
    }

    public Stream? OpenRead(string fileName)
    {
        var path = Path.Combine(Folder, fileName);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    public void Delete(string fileName) => File.Delete(Path.Combine(Folder, fileName));
}
