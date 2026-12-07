using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>
/// Appointments made through the real store, on the real clock: the store compares holds with the current time.
/// </summary>
internal static class AppointmentTestData
{
    public const string Code = "123456";

    public static readonly ContactDetails Juan = new("Juan dela Cruz", "juan@example.com", "0917 123 4567", null);

    /// <summary>Three days ahead, on the hour, so it is always in the future.</summary>
    public static DateTimeOffset Start { get; } = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero).AddDays(3).AddHours(1);

    public static async Task<Service> ServiceAsync(DataAccess data, Guid serviceId)
    {
        await using var system = await data.SystemAsync(TestContext.Current.CancellationToken);
        return await system.Services.AsNoTracking().SingleAsync(service => service.Id == serviceId, TestContext.Current.CancellationToken);
    }

    public static Appointment NewHold(CatalogIsolationTests.SavedCatalog saved, Service service, DateTimeOffset start, ContactDetails? contact = null, Guid? staffId = null, DateTimeOffset? now = null) =>
        Appointment.Hold(saved.BranchId, staffId ?? saved.StaffId, service, start, contact ?? Juan, Code, TimeSpan.FromMinutes(10), now ?? DateTimeOffset.UtcNow);

    public static async Task<Appointment> AddHoldAsync(DataAccess data, Guid clientId, CatalogIsolationTests.SavedCatalog saved, DateTimeOffset? start = null, ContactDetails? contact = null)
    {
        var hold = NewHold(saved, await ServiceAsync(data, saved.ServiceId), start ?? Start, contact);
        (await data.ForClient<IAppointmentStore>(clientId).AddHoldAsync(hold, TestContext.Current.CancellationToken)).Should().Be(HoldOutcome.Held);
        return hold;
    }

    /// <summary>A held appointment confirmed with the right code; returns it with the manage token.</summary>
    public static async Task<(Appointment Appointment, string Token)> AddConfirmedAsync(DataAccess data, Guid clientId, CatalogIsolationTests.SavedCatalog saved, DateTimeOffset? start = null)
    {
        var hold = await AddHoldAsync(data, clientId, saved, start);
        var token = Secrets.NewToken();
        var store = data.ForClient<IAppointmentStore>(clientId);
        var outcome = await store.EnterCodeAsync(
            hold.Id,
            (appointment, customer) => appointment.EnterCode(Code, customer, token, DateTimeOffset.UtcNow),
            TestContext.Current.CancellationToken);
        outcome.Should().Be(CodeOutcome.Confirmed);
        return ((await store.FindAsync(hold.Id, TestContext.Current.CancellationToken))!, token);
    }
}
