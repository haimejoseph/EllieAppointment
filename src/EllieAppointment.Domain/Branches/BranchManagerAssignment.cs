namespace EllieAppointment.Domain.Branches;

/// <summary>A branch manager's access to one branch. A manager has one or more of these.</summary>
public sealed class BranchManagerAssignment : ClientOwnedEntity
{
    public BranchManagerAssignment(Guid userId, Guid branchId, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        UserId = userId;
        BranchId = branchId;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private BranchManagerAssignment()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid BranchId { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }
}
