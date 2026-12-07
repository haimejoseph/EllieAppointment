using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Tests.Availability;

public sealed class StaffAssignerTests
{
    private static readonly Guid _ana = Guid.Parse("0190a000-0000-7000-8000-00000000000a");
    private static readonly Guid _ben = Guid.Parse("0190a000-0000-7000-8000-00000000000b");
    private static readonly Guid _cara = Guid.Parse("0190a000-0000-7000-8000-00000000000c");

    [Fact]
    public void The_free_person_with_the_fewest_appointments_that_day_is_picked()
    {
        var assigner = new FewestAppointmentsAssigner(new FixedRandom(0));

        assigner.Pick([_ana, _ben, _cara], new Dictionary<Guid, int> { [_ana] = 3, [_ben] = 1, [_cara] = 2 }).Should().Be(_ben);
    }

    [Fact]
    public void Someone_without_appointments_counts_as_zero()
    {
        var assigner = new FewestAppointmentsAssigner(new FixedRandom(0));

        assigner.Pick([_ana, _ben], new Dictionary<Guid, int> { [_ana] = 1 }).Should().Be(_ben);
    }

    [Fact]
    public void Only_the_free_staff_are_considered()
    {
        var assigner = new FewestAppointmentsAssigner(new FixedRandom(0));

        assigner.Pick([_ana], new Dictionary<Guid, int> { [_ana] = 5, [_ben] = 0 }).Should().Be(_ana);
    }

    [Fact]
    public void A_tie_is_broken_by_the_random_source_among_the_tied_only()
    {
        var counts = new Dictionary<Guid, int> { [_ana] = 1, [_ben] = 1, [_cara] = 4 };

        new FewestAppointmentsAssigner(new FixedRandom(0)).Pick([_cara, _ben, _ana], counts).Should().Be(_ana);
        new FewestAppointmentsAssigner(new FixedRandom(1)).Pick([_cara, _ben, _ana], counts).Should().Be(_ben);
        new FewestAppointmentsAssigner(new FixedRandom(1)).Pick([_ana, _ben, _cara], counts).Should().Be(_ben, "the order the staff come in does not matter");
    }

    [Fact]
    public void A_real_random_source_spreads_ties_over_everyone_tied()
    {
        var assigner = new FewestAppointmentsAssigner(new Random(7));

        var picked = Enumerable.Range(0, 200).Select(_ => assigner.Pick([_ana, _ben, _cara], new Dictionary<Guid, int>())).ToHashSet();

        picked.Should().BeEquivalentTo([_ana, _ben, _cara]);
    }

    [Fact]
    public void There_must_be_someone_to_pick()
    {
        var pick = () => new FewestAppointmentsAssigner(new Random(1)).Pick([], new Dictionary<Guid, int>());

        pick.Should().Throw<ArgumentException>();
    }

    /// <summary>Always answers the same index, so a test decides the tiebreak.</summary>
    private sealed class FixedRandom(int index) : Random
    {
        public override int Next(int maxValue) => index;
    }
}
