using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using EllieAppointment.Tests.Shared;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>
/// The searches behind reminders and "request not completed" notices, and the background upkeep across clients, on
/// the real database. The upkeep changes every client's rows, so its tests use a database of their own.
/// </summary>
public sealed class AppointmentNoticeStoreTests(PostgresFixture postgres)
{
    private static readonly TimeSpan _lead = TimeSpan.FromHours(24);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reminders_due_are_the_clients_own_confirmed_appointments_in_the_lead_time_not_yet_reminded()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var otherSaved = await CatalogIsolationTests.AddCatalogAsync(data, other.Id);
        var start = AppointmentTestData.Start;
        var (due, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var (confirmedLate, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved, start.AddHours(2));
        var (later, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved, start.AddDays(2));
        await AppointmentTestData.AddHoldAsync(data, client.Id, saved, start.AddHours(4));
        await AppointmentTestData.AddConfirmedAsync(data, other.Id, otherSaved);
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            var confirmedAt = start.AddHours(-1);
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET status_changed_utc = {confirmedAt} WHERE id = {confirmedLate.Id}", _cancellationToken);
        }

        var store = data.ForClient<IAppointmentStore>(client.Id);
        var now = start.AddHours(-23);

        (await store.ListDueRemindersAsync(now, _lead, _cancellationToken)).Should().Equal(due.Id);
        later.Id.Should().NotBe(due.Id);

        var token = Secrets.NewToken();
        (await store.UpdateAsync(due.Id, appointment => appointment.Remind(token, _lead, now), _cancellationToken)).Succeeded.Should().BeTrue();

        (await store.ListDueRemindersAsync(now, _lead, _cancellationToken)).Should().BeEmpty();
        (await store.FindByManageTokenHashAsync(Secrets.Hash(token), _cancellationToken))!.Id.Should().Be(due.Id);
        (await data.ForClient<IAppointmentStore>(other.Id).FindByManageTokenHashAsync(Secrets.Hash(token), _cancellationToken))
            .Should().BeNull("a link works only on its own client's site");
    }

    [Fact]
    public async Task Notices_due_are_runs_out_holds_without_a_newer_request_from_the_same_person()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var start = AppointmentTestData.Start;
        var maria = AppointmentTestData.Juan with { Name = "Maria", Email = "maria@example.com" };
        var first = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, start, maria);
        var retried = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, start.AddHours(1), maria with { Email = "MARIA@example.com" });
        var juan = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, start.AddHours(2));
        var guessed = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, start.AddHours(3), maria with { Email = "guess@example.com" });
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET code_attempts = {Appointment.MaxCodeAttempts}, status = 'Expired' WHERE id = {guessed.Id}", _cancellationToken);
        }

        var store = data.ForClient<IAppointmentStore>(client.Id);
        var now = DateTimeOffset.UtcNow.AddMinutes(11);

        (await store.ListDueExpiryNoticesAsync(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(-6), _cancellationToken)).Should().BeEmpty("the holds still run");
        (await store.ListDueExpiryNoticesAsync(now, now.AddHours(-6), _cancellationToken)).Should().BeEquivalentTo([retried.Id, juan.Id]);
        first.Id.Should().NotBe(retried.Id);

        (await store.UpdateAsync(juan.Id, appointment => appointment.RecordExpiryNotice(now), _cancellationToken)).Succeeded.Should().BeTrue();
        (await store.ListDueExpiryNoticesAsync(now, now.AddHours(-6), _cancellationToken)).Should().Equal(retried.Id);
        (await store.ListDueExpiryNoticesAsync(now.AddHours(7), now.AddHours(1), _cancellationToken)).Should().BeEmpty("too long ago");
    }

    [Fact]
    public async Task The_upkeep_expires_holds_completes_past_appointments_and_finds_clients_with_notices()
    {
        await using var data = new DataAccess(await TestDatabase.CreateAsync(postgres.ConnectionString, _cancellationToken));
        var active = await data.CreateClientAsync(_cancellationToken);
        var suspended = await data.CreateClientAsync(_cancellationToken);
        var cancelled = await data.CreateClientAsync(_cancellationToken);
        var quiet = await data.CreateClientAsync(_cancellationToken);
        var start = AppointmentTestData.Start;
        var appointments = new Dictionary<Guid, Appointment>();
        foreach (var client in new[] { active, suspended, cancelled, quiet })
        {
            var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
            appointments[client.Id] = (await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved, client == quiet ? start.AddDays(5) : start)).Appointment;
        }

        var (past, _) = await AppointmentTestData.AddConfirmedAsync(data, quiet.Id, await CatalogIsolationTests.AddCatalogAsync(data, quiet.Id), start.AddHours(5));
        var (marked, _) = await AppointmentTestData.AddConfirmedAsync(data, quiet.Id, await CatalogIsolationTests.AddCatalogAsync(data, quiet.Id), start.AddHours(7));
        var hold = await AppointmentTestData.AddHoldAsync(data, quiet.Id, await CatalogIsolationTests.AddCatalogAsync(data, quiet.Id), start.AddHours(9));
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            await system.Database.ExecuteSqlAsync($"UPDATE clients SET status = 'Suspended' WHERE id = {suspended.Id}", _cancellationToken);
            await system.Database.ExecuteSqlAsync($"UPDATE clients SET status = 'Cancelled' WHERE id = {cancelled.Id}", _cancellationToken);
            await ShiftAsync(system, past.Id, TimeSpan.FromDays(-6));
            await ShiftAsync(system, marked.Id, TimeSpan.FromDays(-6));
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET status = 'NoShow' WHERE id = {marked.Id}", _cancellationToken);
        }

        var store = new AppointmentUpkeepStore(data.SystemFactory);
        var now = DateTimeOffset.UtcNow.AddMinutes(11);

        (await store.ClientsWithNoticesDueAsync(start.AddHours(-23), _lead, start.AddHours(-30), _cancellationToken))
            .Should().BeEquivalentTo([new ClientWithNotices(active.Id, ClientStatus.Active), new ClientWithNotices(suspended.Id, ClientStatus.Suspended)]);
        (await store.ClientsWithNoticesDueAsync(now, _lead, now.AddHours(-6), _cancellationToken))
            .Should().Equal([new ClientWithNotices(quiet.Id, ClientStatus.Active)], "its hold ran out");

        (await store.ExpireHoldsAsync(now, _cancellationToken)).Should().Be(1);
        (await store.CompletePastAsync(now - Appointment.CompletedAfterEnd, now, _cancellationToken)).Should().Be(1);

        await using var check = await data.SystemAsync(_cancellationToken);
        var statuses = await check.Appointments.ToDictionaryAsync(appointment => appointment.Id, appointment => appointment.Status, _cancellationToken);
        statuses[hold.Id].Should().Be(AppointmentStatus.Expired);
        statuses[past.Id].Should().Be(AppointmentStatus.Completed);
        statuses[marked.Id].Should().Be(AppointmentStatus.NoShow, "a mark made by staff stays");
        statuses[appointments[active.Id].Id].Should().Be(AppointmentStatus.Confirmed, "it has not happened yet");
    }

    /// <summary>Moves an appointment in time, as if it had been made long ago.</summary>
    private Task ShiftAsync(SystemDbContext system, Guid appointmentId, TimeSpan by) =>
        system.Database.ExecuteSqlAsync(
            $"""
            UPDATE appointments SET start_utc = start_utc + {by}, end_utc = end_utc + {by},
                blocked_start_utc = blocked_start_utc + {by}, blocked_end_utc = blocked_end_utc + {by}
            WHERE id = {appointmentId}
            """,
            _cancellationToken);
}
