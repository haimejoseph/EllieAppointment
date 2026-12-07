namespace EllieAppointment.Domain.Availability;

/// <summary>
/// Time the whole branch takes no appointments though it is open (a staff meeting, a delivery). Stored in UTC.
/// Only <see cref="ClientSchedule"/> adds or removes them.
/// </summary>
public sealed class BranchBlockedTime : ClientOwnedEntity
{
    internal BranchBlockedTime(Guid branchId, InstantRange time, string? reason, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        BranchId = branchId;
        StartUtc = time.Start;
        EndUtc = time.End;
        Reason = ScheduleText.Clean(reason);
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private BranchBlockedTime()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public DateTimeOffset StartUtc { get; private set; }

    public DateTimeOffset EndUtc { get; private set; }

    /// <summary>Plain text for the admin pages.</summary>
    public string? Reason { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public InstantRange Time => new(StartUtc, EndUtc);
}
