namespace EllieAppointment.Domain.Catalog;

/// <summary>A service switched on at a branch. No row means the branch does not offer it.</summary>
public sealed class BranchService : ClientOwnedEntity
{
    public BranchService(Guid branchId, Guid serviceId, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        BranchId = branchId;
        ServiceId = serviceId;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private BranchService()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid ServiceId { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }
}
