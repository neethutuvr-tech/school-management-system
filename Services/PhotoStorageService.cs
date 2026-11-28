using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;

namespace SchoolManagement.Services;

public sealed record StoredPhoto(byte[] Content, string ContentType);

public sealed class PhotoStorageService(HttpClient http, IConfiguration configuration)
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

        var safeCategory = category is "students" or "teachers" ? category : "other";
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var objectPath = $"{safeCategory}/{fileName}";
        var bucket = StorageBucket();
        var requestUri = $"{StorageBaseUrl()}/storage/v1/object/{EscapeSegment(bucket)}/{EscapePath(objectPath)}";

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri);
        AddServiceAuthorization(request);
        request.Headers.TryAddWithoutValidation("x-upsert", "false");
        request.Content = new StreamContent(file.OpenReadStream());
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(ContentTypeFor(extension));

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Supabase Storage rejected the profile photo (HTTP {(int)response.StatusCode}). Check the private bucket and service configuration.");

        // Only the opaque object path is persisted. The service key remains in host secrets.
        return $"/profile-photos/{safeCategory}/{fileName}";
    }

    public async Task<StoredPhoto?> ReadAsync(string category, string fileName, CancellationToken cancellationToken = default)
    {
        if (category is not "students" and not "teachers" || !IsSafeFileName(fileName)) return null;

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var objectPath = $"{category}/{fileName}";
        var requestUri = $"{StorageBaseUrl()}/storage/v1/object/authenticated/{EscapeSegment(StorageBucket())}/{EscapePath(objectPath)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        AddServiceAuthorization(request);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Supabase Storage could not return the profile photo (HTTP {(int)response.StatusCode}).");

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new MemoryStream();
        var buffer = new byte[32 * 1024];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length + read > MaximumBytes)
                throw new InvalidDataException("The stored profile photo exceeds the allowed size.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return new StoredPhoto(output.ToArray(), ContentTypeFor(extension));
    }

    private string StorageBaseUrl()
    {
        var value = configuration["Supabase:Url"] ?? configuration["SUPABASE_URL"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("Set SUPABASE_URL to the HTTPS URL of the Supabase project.");
        return uri.ToString().TrimEnd('/');
    }

    private string StorageBucket()
    {
        var value = configuration["Supabase:StorageBucket"] ?? configuration["SUPABASE_STORAGE_BUCKET"];
        if (string.IsNullOrWhiteSpace(value) || value.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')))
            throw new InvalidOperationException("Set SUPABASE_STORAGE_BUCKET to the private profile-photo bucket name.");
        return value;
    }

    private void AddServiceAuthorization(HttpRequestMessage request)
    {
        var key = configuration["Supabase:ServiceRoleKey"] ?? configuration["SUPABASE_SERVICE_ROLE_KEY"];
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Set SUPABASE_SERVICE_ROLE_KEY as a hosting secret. Never expose it in a browser or commit it.");
        request.Headers.TryAddWithoutValidation("apikey", key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    private static string EscapeSegment(string value) => Uri.EscapeDataString(value);
    private static string EscapePath(string value) => string.Join('/', value.Split('/').Select(Uri.EscapeDataString));

    private static bool IsSafeFileName(string fileName) =>
        Path.GetFileName(fileName) == fileName
        && Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _)
        && Extensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());

    private static string ContentTypeFor(string extension) => extension switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "application/octet-stream"
    };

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
