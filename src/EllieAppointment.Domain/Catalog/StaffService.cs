namespace EllieAppointment.Domain.Catalog;

/// <summary>A service a staff member performs.</summary>
public sealed class StaffService : ClientOwnedEntity
{
    public StaffService(Guid staffId, Guid serviceId, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        StaffId = staffId;
        ServiceId = serviceId;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private StaffService()
    {
    }

    public Guid Id { get; private set; }

    public Guid StaffId { get; private set; }

    public Guid ServiceId { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }
}
