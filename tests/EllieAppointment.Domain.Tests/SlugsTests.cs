namespace EllieAppointment.Domain.Tests;

public sealed class SlugsTests
{
    [Theory]
    [InlineData("demo1")]
    [InlineData("bella-salon")]
    [InlineData("a")]
    [InlineData("123")]
    public void Valid_slugs_are_accepted(string slug) => Slugs.IsValid(slug).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Demo1")]
    [InlineData("-demo")]
    [InlineData("demo-")]
    [InlineData("demo_1")]
    [InlineData("demo.1")]
    [InlineData("demo 1")]
    [InlineData("café")]
    public void Invalid_slugs_are_rejected(string? slug) => Slugs.IsValid(slug).Should().BeFalse();

    [Fact]
    public void Slugs_are_limited_to_63_characters()
    {
        Slugs.IsValid(new string('a', 63)).Should().BeTrue();
        Slugs.IsValid(new string('a', 64)).Should().BeFalse();
    }
}
