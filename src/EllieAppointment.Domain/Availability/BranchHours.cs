namespace EllieAppointment.Domain.Availability;

/// <summary>One range of a branch's weekly opening hours. Only <see cref="ClientSchedule"/> adds or removes them.</summary>
public sealed class BranchHours : ClientOwnedEntity
{
    internal BranchHours(Guid branchId, WeeklyRange range, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        BranchId = branchId;
        Day = range.Day;
        StartMinute = range.Time.StartMinute;
        EndMinute = range.Time.EndMinute;
    }

    private BranchHours()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public int StartMinute { get; private set; }

    public int EndMinute { get; private set; }

    public WeeklyRange Range => new(Day, new TimeOfDayRange(StartMinute, EndMinute));
}
