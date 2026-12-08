using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>
/// The database's double-booking guard (5.3): one staff member's taken times, buffers included, never overlap while
/// the appointments keep their time, however the requests race.
/// </summary>
public sealed class DoubleBookingTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Parallel_holds_for_the_same_staff_member_and_time_give_exactly_one_success()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
        {
            var hold = AppointmentTestData.NewHold(saved, service, AppointmentTestData.Start, AppointmentTestData.Juan with { Email = $"customer{index}@example.com" });
            return data.ForClient<IAppointmentStore>(client.Id).AddHoldAsync(hold, _cancellationToken);
        }));

        outcomes.Count(outcome => outcome == HoldOutcome.Held).Should().Be(1);
        outcomes.Count(outcome => outcome == HoldOutcome.SlotTaken).Should().Be(7);
        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Appointments.CountAsync(appointment => appointment.ClientId == client.Id, _cancellationToken)).Should().Be(1);
    }

    [Fact]
    public async Task The_same_time_with_two_staff_members_is_two_appointments()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);
        var bea = await AddStaffAsync(data, client.Id, saved.BranchId, "Bea");

        var outcomes = await Task.WhenAll(
            data.ForClient<IAppointmentStore>(client.Id).AddHoldAsync(AppointmentTestData.NewHold(saved, service, AppointmentTestData.Start), _cancellationToken),
            data.ForClient<IAppointmentStore>(client.Id).AddHoldAsync(AppointmentTestData.NewHold(saved, service, AppointmentTestData.Start, staffId: bea), _cancellationToken));

        outcomes.Should().AllBeEquivalentTo(HoldOutcome.Held);
    }

    [Fact]
    public async Task Buffers_cannot_overlap_but_an_appointment_may_start_when_the_previous_buffer_ends()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);
        service.SetBuffers(0, 15);
        var store = data.ForClient<IAppointmentStore>(client.Id);
        var start = AppointmentTestData.Start;
        (await store.AddHoldAsync(AppointmentTestData.NewHold(saved, service, start), _cancellationToken)).Should().Be(HoldOutcome.Held);

        // 45 minutes plus 15 of cleanup: the next one can start an hour later, not at the 45-minute mark.
        (await store.AddHoldAsync(AppointmentTestData.NewHold(saved, service, start.AddMinutes(45)), _cancellationToken)).Should().Be(HoldOutcome.SlotTaken);
        (await store.AddHoldAsync(AppointmentTestData.NewHold(saved, service, start.AddMinutes(60)), _cancellationToken)).Should().Be(HoldOutcome.Held);

        // A buffer before the appointment counts too.
        service.SetBuffers(30, 0);
        (await store.AddHoldAsync(AppointmentTestData.NewHold(saved, service, start.AddMinutes(130)), _cancellationToken)).Should().Be(HoldOutcome.SlotTaken);
        (await store.AddHoldAsync(AppointmentTestData.NewHold(saved, service, start.AddMinutes(150)), _cancellationToken)).Should().Be(HoldOutcome.Held);
    }

    [Fact]
    public async Task An_expired_hold_frees_the_time()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);
        var store = data.ForClient<IAppointmentStore>(client.Id);
        var stale = AppointmentTestData.NewHold(saved, service, AppointmentTestData.Start, now: DateTimeOffset.UtcNow.AddMinutes(-11));
        (await store.AddHoldAsync(stale, _cancellationToken)).Should().Be(HoldOutcome.Held);

        var fresh = AppointmentTestData.NewHold(saved, service, AppointmentTestData.Start, AppointmentTestData.Juan with { Email = "maria@example.com" });

        (await store.AddHoldAsync(fresh, _cancellationToken)).Should().Be(HoldOutcome.Held);
        (await store.FindAsync(stale.Id, _cancellationToken))!.Status.Should().Be(AppointmentStatus.Expired);
    }

    [Fact]
    public async Task Cancelled_appointments_do_not_take_the_time_and_the_guard_applies_to_any_writer()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (first, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);
        var second = AppointmentTestData.NewHold(saved, service, AppointmentTestData.Start.AddMinutes(30), AppointmentTestData.Juan with { Email = "maria@example.com" });
        (await data.ForClient<IAppointmentStore>(client.Id).AddHoldAsync(second, _cancellationToken)).Should().Be(HoldOutcome.SlotTaken);

        // Even the all-clients login cannot bring the first back while the second holds the time.
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET status = 'Cancelled', cancelled_by = 'Business' WHERE id = {first.Id}", _cancellationToken);
        }

        (await data.ForClient<IAppointmentStore>(client.Id).AddHoldAsync(second, _cancellationToken)).Should().Be(HoldOutcome.Held);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            var restore = () => system.Database.ExecuteSqlAsync($"UPDATE appointments SET status = 'Confirmed', cancelled_by = NULL WHERE id = {first.Id}", _cancellationToken);
            (await restore.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ExclusionViolation);
        }
    }

    internal static async Task<Guid> AddStaffAsync(DataAccess data, Guid clientId, Guid branchId, string name)
    {
        await using var system = await data.SystemAsync(TestContext.Current.CancellationToken);
        var service = await system.Services.FirstAsync(candidate => candidate.ClientId == clientId, TestContext.Current.CancellationToken);
        var member = new Staff(branchId, name, DataAccess.Now);
        member.AssignToClient(clientId);
        var link = new StaffService(member.Id, service.Id, DataAccess.Now);
        link.AssignToClient(clientId);
        system.AddRange(member, link);
        await system.SaveChangesAsync(TestContext.Current.CancellationToken);
        return member.Id;
    }
}
