namespace EllieAppointment.Domain.Availability;

/// <summary>
/// One range of a staff member's own weekly hours, used only when <see cref="Catalog.Staff.HasOwnHours"/> is set.
/// Only <see cref="ClientSchedule"/> adds or removes them.
/// </summary>
public sealed class StaffHours : ClientOwnedEntity
{
    internal StaffHours(Guid staffId, WeeklyRange range, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        StaffId = staffId;
        Day = range.Day;
        StartMinute = range.Time.StartMinute;
        EndMinute = range.Time.EndMinute;
    }

    private StaffHours()
    {
    }

    public Guid Id { get; private set; }

    public Guid StaffId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public int StartMinute { get; private set; }

    public int EndMinute { get; private set; }

    public WeeklyRange Range => new(Day, new TimeOfDayRange(StartMinute, EndMinute));
}
