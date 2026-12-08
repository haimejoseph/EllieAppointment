using EllieAppointment.Application.Files;
using EllieAppointment.Infrastructure.Images;
using SkiaSharp;

namespace EllieAppointment.Infrastructure.Tests.Images;

public sealed class SkiaImageProcessorTests
{
    private readonly SkiaImageProcessor _processor = new();

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void A_photo_becomes_a_square_jpeg_of_the_requested_size(SKEncodedImageFormat format)
    {
        var photo = Encode(RedLeftBlueRight(1200, 800), format);

        var result = _processor.ToSquareJpeg(photo, 512);

        FileTypes.Detect(result).Should().Be(FileTypes.Jpeg);
        using var decoded = SKBitmap.Decode(result);
        (decoded.Width, decoded.Height).Should().Be((512, 512));
    }

    [Fact]
    public void The_middle_square_is_kept()
    {
        using var decoded = SKBitmap.Decode(_processor.ToSquareJpeg(Encode(RedLeftBlueRight(200, 100), SKEncodedImageFormat.Png), 64));

        IsRed(decoded.GetPixel(5, 32)).Should().BeTrue();
        IsBlue(decoded.GetPixel(58, 32)).Should().BeTrue();
    }

    [Fact]
    public void A_sideways_phone_photo_is_turned_upright_from_its_orientation_tag()
    {
        // Orientation 6: the camera stored the picture turned left, so its left side is the top of the real picture.
        var photo = WithOrientation(Encode(RedLeftBlueRight(200, 100), SKEncodedImageFormat.Jpeg), orientation: 6);

        using var decoded = SKBitmap.Decode(_processor.ToSquareJpeg(photo, 64));

        IsRed(decoded.GetPixel(32, 5)).Should().BeTrue();
        IsBlue(decoded.GetPixel(32, 58)).Should().BeTrue();
    }

    [Fact]
    public void A_transparent_background_becomes_white()
    {
        using var transparent = new SKBitmap(new SKImageInfo(100, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
        transparent.Erase(SKColors.Transparent);

        using var decoded = SKBitmap.Decode(_processor.ToSquareJpeg(Encode(transparent, SKEncodedImageFormat.Png), 32));

        decoded.GetPixel(16, 16).Red.Should().BeGreaterThan(240);
        decoded.GetPixel(16, 16).Blue.Should().BeGreaterThan(240);
    }

    [Fact]
    public void Content_that_is_not_an_image_is_refused()
    {
        _processor.ToSquareJpeg("MZ this is a program"u8.ToArray(), 64).Should().BeNull();
        _processor.ToSquareJpeg([0xFF, 0xD8, 0xFF, 0xE0, 0, 0], 64).Should().BeNull("a JPEG header alone is not a picture");
        _processor.ToSquareJpeg([], 64).Should().BeNull();
    }

    [Fact]
    public void A_picture_with_more_pixels_than_allowed_is_refused_before_decoding()
    {
        var photo = Encode(RedLeftBlueRight(200, 100), SKEncodedImageFormat.Png);

        new SkiaImageProcessor(maxPixels: 19_999).ToSquareJpeg(photo, 64).Should().BeNull();
        new SkiaImageProcessor(maxPixels: 20_000).ToSquareJpeg(photo, 64).Should().NotBeNull();
    }

    [Fact]
    public void A_large_picture_shrinks_to_fit_and_keeps_its_shape()
    {
        var photo = Encode(RedLeftBlueRight(3000, 1000), SKEncodedImageFormat.Jpeg);

        using var decoded = SKBitmap.Decode(_processor.FitWithin(photo, 2000, 2000, ImageFormat.Jpeg));

        (decoded.Width, decoded.Height).Should().Be((2000, 667));
        IsRed(decoded.GetPixel(10, 300)).Should().BeTrue();
        IsBlue(decoded.GetPixel(1990, 300)).Should().BeTrue();
    }

    [Fact]
    public void A_small_picture_is_not_enlarged()
    {
        using var decoded = SKBitmap.Decode(_processor.FitWithin(Encode(RedLeftBlueRight(300, 100), SKEncodedImageFormat.Png), 800, 300, ImageFormat.Png));

        (decoded.Width, decoded.Height).Should().Be((300, 100));
    }

    [Fact]
    public void A_logo_keeps_its_transparency_as_a_png()
    {
        using var transparent = new SKBitmap(new SKImageInfo(100, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
        transparent.Erase(SKColors.Transparent);

        var result = _processor.FitWithin(Encode(transparent, SKEncodedImageFormat.Png), 800, 300, ImageFormat.Png);

        FileTypes.Detect(result).Should().Be(FileTypes.Png);
        using var decoded = SKBitmap.Decode(result);
        decoded.GetPixel(50, 50).Alpha.Should().Be(0);
    }

    [Fact]
    public void Fitting_refuses_what_is_not_a_picture_or_has_too_many_pixels()
    {
        _processor.FitWithin("MZ this is a program"u8.ToArray(), 800, 300, ImageFormat.Png).Should().BeNull();
        new SkiaImageProcessor(maxPixels: 19_999).FitWithin(Encode(RedLeftBlueRight(200, 100), SKEncodedImageFormat.Png), 800, 300, ImageFormat.Jpeg).Should().BeNull();
    }

    private static SKBitmap RedLeftBlueRight(int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var red = new SKPaint { Color = SKColors.Red };
        using var blue = new SKPaint { Color = SKColors.Blue };
        canvas.DrawRect(0, 0, width / 2f, height, red);
        canvas.DrawRect(width / 2f, 0, width / 2f, height, blue);
        return bitmap;
    }

    private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using (bitmap)
        {
            using var data = bitmap.Encode(format, 95);
            return data.ToArray();
        }
    }

    /// <summary>Adds an EXIF block with only an orientation tag, as a phone camera writes it.</summary>
    private static byte[] WithOrientation(byte[] jpeg, ushort orientation)
    {
        byte[] exif =
        [
            .. "Exif\0\0"u8,
            .. "II"u8, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, // little-endian TIFF header, first directory at 8
            0x01, 0x00, // one entry
            0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, 0x00, 0x00, 0x00, // orientation, SHORT, 1 value
            0x00, 0x00, 0x00, 0x00, // no next directory
        ];
        var length = exif.Length + 2;
        return [.. jpeg[..2], 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif, .. jpeg[2..]];
    }

    private static bool IsRed(SKColor color) => color.Red > 200 && color.Blue < 60;

    private static bool IsBlue(SKColor color) => color.Blue > 200 && color.Red < 60;
}
