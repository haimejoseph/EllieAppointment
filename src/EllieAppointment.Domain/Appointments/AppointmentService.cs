using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Appointments;

/// <summary>
/// A service in an appointment, with its name, length, buffers, and price as they were when the appointment was
/// made, so changing the service later never rewrites past appointments. Exactly one per appointment in v1.
/// </summary>
public sealed class AppointmentService : ClientOwnedEntity
{
    internal AppointmentService(Guid appointmentId, Service service, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        AppointmentId = appointmentId;
        ServiceId = service.Id;
        ServiceName = service.Name;
        DurationMinutes = service.DurationMinutes;
        BufferBeforeMinutes = service.BufferBeforeMinutes;
        BufferAfterMinutes = service.BufferAfterMinutes;
        Price = service.Price;
    }

    private AppointmentService()
    {
    }

    public Guid Id { get; private set; }

    public Guid AppointmentId { get; private set; }

    public Guid ServiceId { get; private set; }

    public string ServiceName { get; private set; } = null!;

    public int DurationMinutes { get; private set; }

    public int BufferBeforeMinutes { get; private set; }

    public int BufferAfterMinutes { get; private set; }

    /// <summary>Null when the price was not shown.</summary>
    public decimal? Price { get; private set; }
}
