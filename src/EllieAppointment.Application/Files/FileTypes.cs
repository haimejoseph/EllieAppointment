using System.Text;

namespace EllieAppointment.Application.Files;

public sealed record DetectedFileType(string ContentType, string Extension);

/// <summary>
/// Recognizes a file by its first bytes, never by its name or the type the browser claims, so a script renamed to
/// <c>receipt.pdf</c> is refused.
/// </summary>
public static class FileTypes
{
    public static readonly DetectedFileType Pdf = new("application/pdf", ".pdf");
    public static readonly DetectedFileType Png = new("image/png", ".png");
    public static readonly DetectedFileType Jpeg = new("image/jpeg", ".jpg");

    private static readonly byte[] _pdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] _jpegSignature = [0xFF, 0xD8, 0xFF];

    /// <returns>The file type, or null when it is none of PDF, PNG, or JPEG.</returns>
    public static DetectedFileType? Detect(ReadOnlySpan<byte> content) =>
        content.StartsWith(_pdfSignature) ? Pdf
        : content.StartsWith(_pngSignature) ? Png
        : content.StartsWith(_jpegSignature) ? Jpeg
        : null;

    /// <summary>
    /// A display name that is safe in a download header: letters, digits, spaces, dots, hyphens, and underscores,
    /// up to 100 characters, always ending in the detected extension.
    /// </summary>
    public static string CleanFileName(string? fileName, DetectedFileType type, string fallback)
    {
        var name = Path.GetFileNameWithoutExtension(Path.GetFileName(fileName ?? ""));
        var builder = new StringBuilder();
        foreach (var character in name)
        {
            if (char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_' or '.')
            {
                builder.Append(character);
            }
        }

        var cleaned = builder.ToString().Trim(' ', '.');
        if (cleaned.Length == 0)
        {
            cleaned = fallback;
        }

        return (cleaned.Length > 90 ? cleaned[..90] : cleaned) + type.Extension;
    }
}
