using EllieAppointment.Application.Export;

namespace EllieAppointment.Application.Tests.Export;

public sealed class CsvTests
{
    [Fact]
    public void Values_are_written_in_an_invariant_format()
    {
        var csv = Csv.Build(["Name", "Amount", "Day", "At", "Months", "Note"],
            [["Bella", 1500.5m, new DateOnly(2026, 1, 24), new DateTimeOffset(2026, 1, 24, 9, 30, 0, TimeSpan.FromHours(8)), 3, null]]);

        csv.Should().Be("Name,Amount,Day,At,Months,Note\r\nBella,1500.50,2026-01-24,2026-01-24 01:30:00Z,3,\r\n");
    }

    [Fact]
    public void Commas_quotes_and_line_breaks_are_quoted()
    {
        var csv = Csv.Build(["Note"], [["Paid, \"late\"\nsecond line"]]);

        csv.Should().Be("Note\r\n\"Paid, \"\"late\"\"\nsecond line\"\r\n");
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://evil\")", "'=HYPERLINK")]
    [InlineData("+1+1", "'+1+1")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    public void Text_that_looks_like_a_formula_is_made_harmless(string text, string expectedStart)
    {
        var cell = Csv.Build(["Note"], [[text]]).Split("\r\n")[1];

        cell.TrimStart('"').Should().StartWith(expectedStart);
    }
}
