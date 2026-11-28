using Microsoft.AspNetCore.Hosting;

namespace SchoolManagement.Services;

public sealed class PhotoStorageService(IWebHostEnvironment environment)
{
    private const long MaximumBytes = 4 * 1024 * 1024;
    private static readonly HashSet<string> Extensions = [".jpg", ".jpeg", ".png", ".webp"];

    public async Task<string?> SaveAsync(IFormFile? file, string category, CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0) return null;
        if (file.Length > MaximumBytes) throw new InvalidDataException("Choose an image smaller than 4 MB.");

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!Extensions.Contains(extension)) throw new InvalidDataException("Use a JPG, PNG or WebP image.");
        if (!await HasValidSignatureAsync(file, extension, cancellationToken))
            throw new InvalidDataException("The uploaded file is not a valid image of the selected type.");

        var webRoot = environment.WebRootPath;
        if (string.IsNullOrWhiteSpace(webRoot)) webRoot = Path.Combine(environment.ContentRootPath, "wwwroot");
        var safeCategory = category is "students" or "teachers" ? category : "other";
        var folder = Path.Combine(webRoot, "uploads", safeCategory);
        Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var destination = Path.Combine(folder, fileName);
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var input = file.OpenReadStream();
        await input.CopyToAsync(output, cancellationToken);
        return $"/uploads/{safeCategory}/{fileName}";
    }

    private static async Task<bool> HasValidSignatureAsync(IFormFile file, string extension, CancellationToken cancellationToken)
    {
        var bytes = new byte[12];
        await using var stream = file.OpenReadStream();
        var count = await stream.ReadAsync(bytes.AsMemory(), cancellationToken);
        return extension switch
        {
            ".jpg" or ".jpeg" => count >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            ".png" => count >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".webp" => count >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
    }
}
