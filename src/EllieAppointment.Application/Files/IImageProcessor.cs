namespace EllieAppointment.Application.Files;

/// <summary>Image resizing. Re-encoding also drops the original's metadata, such as the GPS location of a phone photo.</summary>
public interface IImageProcessor
{
    /// <summary>
    /// Turns the photo upright (from its orientation tag), crops the middle square, and scales it to
    /// <paramref name="size"/> by <paramref name="size"/> pixels as a JPEG.
    /// </summary>
    /// <returns>The JPEG bytes, or null when the content cannot be read as an image or has too many pixels.</returns>
    byte[]? ToSquareJpeg(byte[] content, int size);
}
