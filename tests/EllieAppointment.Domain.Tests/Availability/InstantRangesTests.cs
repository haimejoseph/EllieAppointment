using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class InstantRangesTests
{
    private static readonly DateTimeOffset _base = Clock.Utc("2026-12-08T00:00:00Z");

    [Fact]
    public void Normalizing_sorts_and_joins_overlapping_and_touching_ranges()
    {
        var normalized = InstantRanges.Normalize([Hours(13, 17), Hours(9, 12), Hours(12, 13), Hours(20, 22), Hours(10, 11)]);

        normalized.Should().Equal(Hours(9, 17), Hours(20, 22));
    }

    [Fact]
    public void Intersecting_keeps_only_time_in_both()
    {
        var branch = new[] { Hours(9, 12), Hours(13, 18) };
        var staff = new[] { Hours(7, 10), Hours(11, 14), Hours(17, 20) };

        InstantRanges.Intersect(branch, staff).Should().Equal(Hours(9, 10), Hours(11, 12), Hours(13, 14), Hours(17, 18));
        InstantRanges.Intersect(branch, []).Should().BeEmpty();
    }

    [Fact]
    public void Subtracting_cuts_holes_trims_edges_and_removes_covered_ranges()
    {
        InstantRanges.Subtract([Hours(9, 17)], [Hours(12, 13)]).Should().Equal(Hours(9, 12), Hours(13, 17));
        InstantRanges.Subtract([Hours(9, 17)], [Hours(8, 10), Hours(16, 18)]).Should().Equal(Hours(10, 16));
        InstantRanges.Subtract([Hours(9, 12), Hours(13, 17)], [Hours(8, 14)]).Should().Equal(Hours(14, 17));
        InstantRanges.Subtract([Hours(9, 17)], [Hours(9, 17)]).Should().BeEmpty();
        InstantRanges.Subtract([Hours(9, 17)], [Hours(18, 19)]).Should().Equal(Hours(9, 17));
    }

    [Fact]
    public void A_range_is_covered_only_when_one_free_stretch_holds_all_of_it()
    {
        var free = InstantRanges.Normalize([Hours(9, 12), Hours(13, 17)]);

        InstantRanges.Covers(free, Hours(9, 12)).Should().BeTrue();
        InstantRanges.Covers(free, Hours(14, 15)).Should().BeTrue();
        InstantRanges.Covers(free, Hours(11, 14)).Should().BeFalse("it crosses the gap");
        InstantRanges.Covers(free, Hours(8, 10)).Should().BeFalse();
        InstantRanges.Covers(free, Hours(16, 18)).Should().BeFalse();
        InstantRanges.Covers([], Hours(9, 10)).Should().BeFalse();
    }

    [Fact]
    public void A_range_must_end_after_it_starts_and_is_kept_in_UTC()
    {
        var create = () => new InstantRange(_base, _base);
        create.Should().Throw<ArgumentException>();

        var manila = new InstantRange(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.FromHours(8)), new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(8)));
        manila.Start.Offset.Should().Be(TimeSpan.Zero);
        manila.Should().Be(Hours(1, 2));
    }

    private static InstantRange Hours(int start, int end) => new(_base.AddHours(start), _base.AddHours(end));
}
