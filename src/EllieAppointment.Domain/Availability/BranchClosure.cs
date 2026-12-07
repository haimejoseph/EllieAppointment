namespace EllieAppointment.Domain.Availability;

/// <summary>
/// Whole days a branch is closed: a holiday, a day off, a renovation. Calendar dates in the client's time zone, not
/// instants, so "closed on December 25" stays that date. Only <see cref="ClientSchedule"/> adds or removes them.
/// </summary>
public sealed class BranchClosure : ClientOwnedEntity
{
    internal BranchClosure(Guid branchId, DateRange dates, string? reason, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        BranchId = branchId;
        FirstDate = dates.First;
        LastDate = dates.Last;
        Reason = ScheduleText.Clean(reason);
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private BranchClosure()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public DateOnly FirstDate { get; private set; }

    public DateOnly LastDate { get; private set; }

    /// <summary>Plain text for the admin pages, such as "Christmas".</summary>
    public string? Reason { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public DateRange Dates => new(FirstDate, LastDate);
}
