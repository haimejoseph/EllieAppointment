namespace EllieAppointment.Domain.Availability;

/// <summary>
/// Time a staff member is away: part of a day or several days. It follows the person if they move to another branch.
/// Stored in UTC. Only <see cref="ClientSchedule"/> adds or removes them.
/// </summary>
public sealed class StaffTimeOff : ClientOwnedEntity
{
    internal StaffTimeOff(Guid staffId, InstantRange time, string? reason, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        StaffId = staffId;
        StartUtc = time.Start;
        EndUtc = time.End;
        Reason = ScheduleText.Clean(reason);
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private StaffTimeOff()
    {
    }

    public Guid Id { get; private set; }

    public Guid StaffId { get; private set; }

    public DateTimeOffset StartUtc { get; private set; }

    public DateTimeOffset EndUtc { get; private set; }

    /// <summary>Plain text for the admin pages, such as "Vacation".</summary>
    public string? Reason { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public InstantRange Time => new(StartUtc, EndUtc);
}
