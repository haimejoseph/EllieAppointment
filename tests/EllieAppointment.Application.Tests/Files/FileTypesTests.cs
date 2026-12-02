using System.Text;
using EllieAppointment.Application.Files;

namespace EllieAppointment.Application.Tests.Files;

public sealed class FileTypesTests
{
    public static byte[] PdfBytes => Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n");

    public static byte[] PngBytes => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    public static byte[] JpegBytes => [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];

    [Fact]
    public void Pdf_png_and_jpeg_are_recognized_by_their_content()
    {
        FileTypes.Detect(PdfBytes).Should().Be(FileTypes.Pdf);
        FileTypes.Detect(PngBytes).Should().Be(FileTypes.Png);
        FileTypes.Detect(JpegBytes).Should().Be(FileTypes.Jpeg);
    }

    [Fact]
    public void Other_content_is_refused_whatever_its_name()
    {
        FileTypes.Detect("MZ\u0090\0 this is an exe renamed to receipt.pdf"u8).Should().BeNull();
        FileTypes.Detect("<html><script>alert(1)</script>"u8).Should().BeNull();
        FileTypes.Detect("GIF89a"u8).Should().BeNull();
        FileTypes.Detect([]).Should().BeNull();
    }

    [Theory]
    [InlineData("GCash receipt.pdf", "GCash receipt.pdf")]
    [InlineData("../../etc/passwd", "passwd.pdf")]
    [InlineData("C:\\Users\\me\\scan.png", "scan.pdf")]
    [InlineData("bad\"name\r\n<x>.pdf", "badnamex.pdf")]
    [InlineData("....", "receipt.pdf")]
    [InlineData(null, "receipt.pdf")]
    public void File_names_are_cleaned_for_downloads(string? name, string expected)
    {
        FileTypes.CleanFileName(name, FileTypes.Pdf, "receipt").Should().Be(expected);
    }

    [Fact]
    public void Long_file_names_are_shortened()
    {
        FileTypes.CleanFileName(new string('a', 300) + ".pdf", FileTypes.Pdf, "receipt").Should().HaveLength(94);
    }
}
