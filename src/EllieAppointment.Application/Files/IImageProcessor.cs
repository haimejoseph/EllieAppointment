namespace EllieAppointment.Application.Files;

/// <summary>PNG keeps transparency (logos); JPEG is smaller for photos.</summary>
public enum ImageFormat
{
    Jpeg,
    Png,
}

/// <summary>Image resizing. Re-encoding also drops the original's metadata, such as the GPS location of a phone photo.</summary>
public interface IImageProcessor
{
    /// <summary>
    /// Turns the photo upright (from its orientation tag), crops the middle square, and scales it to
    /// <paramref name="size"/> by <paramref name="size"/> pixels as a JPEG.
    /// </summary>
    /// <returns>The JPEG bytes, or null when the content cannot be read as an image or has too many pixels.</returns>
    byte[]? ToSquareJpeg(byte[] content, int size);

    /// <summary>
    /// Turns the picture upright and shrinks it, keeping its shape, until it fits in <paramref name="maxWidth"/> by
    /// <paramref name="maxHeight"/> pixels; a smaller picture keeps its size.
    /// </summary>
    /// <returns>The encoded bytes, or null when the content cannot be read as an image or has too many pixels.</returns>
    byte[]? FitWithin(byte[] content, int maxWidth, int maxHeight, ImageFormat format);
}
