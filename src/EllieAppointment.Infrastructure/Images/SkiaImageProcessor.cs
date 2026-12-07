using EllieAppointment.Application.Files;
using SkiaSharp;

namespace EllieAppointment.Infrastructure.Images;

/// <summary>
/// Resizes uploads with SkiaSharp. The image size is read from the header before decoding, so a small file that
/// claims a huge picture is refused instead of filling the server's memory.
/// </summary>
internal sealed class SkiaImageProcessor(long maxPixels = SkiaImageProcessor.MaxPixels) : IImageProcessor
{
    /// <summary>The default limit: about 40 megapixels, more than current phone cameras take.</summary>
    public const long MaxPixels = 40_000_000;

    private const int JpegQuality = 85;

    public byte[]? ToSquareJpeg(byte[] content, int size)
    {
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        var pixels = codec is null ? 0 : (long)codec.Info.Width * codec.Info.Height;
        if (codec is null || pixels is 0 || pixels > maxPixels)
        {
            return null;
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return null;
        }

        using var upright = Upright(decoded, codec.EncodedOrigin);
        var side = Math.Min(upright.Width, upright.Height);
        var square = SKRectI.Create((upright.Width - side) / 2, (upright.Height - side) / 2, side, side);

        using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;

        // A transparent PNG would turn black in a JPEG.
        canvas.Clear(SKColors.White);
        using var image = SKImage.FromBitmap(upright);
        canvas.DrawImage(image, square, SKRect.Create(size, size), new SKSamplingOptions(SKCubicResampler.Mitchell));

        using var snapshot = surface.Snapshot();
        using var jpeg = snapshot.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
        return jpeg?.ToArray();
    }

    /// <summary>Phones store photos sideways with an orientation tag; this applies the tag to the pixels.</summary>
    private static SKBitmap Upright(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return bitmap.Copy();
        }

        var swapsSides = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var (width, height) = swapsSides ? (bitmap.Height, bitmap.Width) : (bitmap.Width, bitmap.Height);
        var result = new SKBitmap(width, height, bitmap.ColorType, bitmap.AlphaType);
        using var canvas = new SKCanvas(result);

        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, width / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, width / 2f, height / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, height / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Translate(width, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1, 0, width / 2f);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(0, height);
                canvas.RotateDegrees(-90);
                canvas.Scale(1, -1, 0, width / 2f);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, height);
                canvas.RotateDegrees(-90);
                break;
        }

        using var image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
        return result;
    }
}
