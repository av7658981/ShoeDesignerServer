namespace ShoeDesigner.Business;

public class AppException(int status, string message) : Exception(message) { public int Status { get; } = status; }
public class ValidationException(string m) : AppException(400, m);
public class ForbiddenException(string m) : AppException(403, m);
public class NotFoundException(string m) : AppException(404, m);
public class DuplicateException(string m) : AppException(409, m);
public class ImageGenerationException(string m) : AppException(502, m);
public class GenerationUnavailableException(string m) : AppException(503, m);

public record ImageData(byte[] Content, string MediaType)
{
    public const int MaxBytes = 10 * 1024 * 1024;

    public string Extension => MediaType switch { "image/png" => ".png", "image/jpeg" => ".jpg", _ => ".webp" };

    /// <summary>Accepts PNG, JPEG or WebP, judged by content only.</summary>
    public static ImageData From(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) throw new ValidationException("An image is required.");
        if (bytes.Length > MaxBytes) throw new ValidationException("The image exceeds 10 MB.");
        ReadOnlySpan<byte> b = bytes;
        if (b.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return new(bytes, "image/png");
        if (b.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })) return new(bytes, "image/jpeg");
        if (b.Length > 12 && b.StartsWith("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return new(bytes, "image/webp");
        throw new ValidationException("Only PNG, JPEG or WebP images are accepted.");
    }
}
