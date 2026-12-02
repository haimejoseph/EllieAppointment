namespace EllieAppointment.Domain.Tests;

public sealed class HostnamesTests
{
    [Theory]
    [InlineData("demo1.localhost", "demo1.localhost")]
    [InlineData("Demo1.LocalHost", "demo1.localhost")]
    [InlineData("  bellasalon.com  ", "bellasalon.com")]
    [InlineData("bellasalon.com.", "bellasalon.com")]
    [InlineData("book.bella-salon.com", "book.bella-salon.com")]
    [InlineData("localhost", "localhost")]
    [InlineData("café.ph", "xn--caf-dma.ph")]
    public void Valid_hostnames_are_normalized(string input, string expected)
    {
        Hostnames.TryNormalize(input, out var hostname).Should().BeTrue();

        hostname.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("demo1.localhost:5000")]
    [InlineData("demo1..localhost")]
    [InlineData("-demo1.localhost")]
    [InlineData("demo1-.localhost")]
    [InlineData("demo_1.localhost")]
    [InlineData("demo1 .localhost")]
    [InlineData("demo1/x.localhost")]
    [InlineData("user@demo1.localhost")]
    public void Invalid_hostnames_are_rejected(string? input)
    {
        Hostnames.TryNormalize(input, out var hostname).Should().BeFalse();

        hostname.Should().BeNull();
    }

    [Fact]
    public void A_label_longer_than_63_characters_is_rejected() =>
        Hostnames.TryNormalize($"{new string('a', 64)}.com", out _).Should().BeFalse();

    [Fact]
    public void A_hostname_longer_than_253_characters_is_rejected()
    {
        var label = new string('a', 63);
        var tooLong = string.Join('.', label, label, label, label); // 255 characters

        Hostnames.TryNormalize(tooLong, out _).Should().BeFalse();
    }

    [Fact]
    public void Normalize_throws_for_an_invalid_hostname()
    {
        var act = () => Hostnames.Normalize("not a host");

        act.Should().Throw<ArgumentException>();
    }
}
