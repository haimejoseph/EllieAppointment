namespace EllieAppointment.Domain.Availability;

/// <summary>
/// One range of a branch's opening hours on a single date, used instead of the weekly hours for that date (longer
/// hours before a holiday, a short day). A closure on the same date wins. Only <see cref="ClientSchedule"/> adds or
/// removes them.
/// </summary>
public sealed class SpecialHours : ClientOwnedEntity
{
    internal SpecialHours(Guid branchId, DateOnly date, TimeOfDayRange time, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        BranchId = branchId;
        Date = date;
        StartMinute = time.StartMinute;
        EndMinute = time.EndMinute;
    }

    private SpecialHours()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>A calendar date in the client's time zone.</summary>
    public DateOnly Date { get; private set; }

    public int StartMinute { get; private set; }

    public int EndMinute { get; private set; }

    public TimeOfDayRange Time => new(StartMinute, EndMinute);
}
