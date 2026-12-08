using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>
/// The business's own appointments and changes of time or staff on the real database: the double-booking guard holds
/// for them as for new holds, however the requests race, and a refused change leaves the appointment as it was.
/// </summary>
public sealed class AppointmentChangeStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_booked_appointment_is_confirmed_and_linked_to_a_new_or_existing_customer()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (online, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var store = data.ForClient<IAppointmentStore>(client.Id);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);

        var again = Book(saved, service, AppointmentTestData.Start.AddHours(2), AppointmentTestData.Juan with { Email = "JUAN@example.com", Mobile = "0918 765 4321" });
        var newcomer = Book(saved, service, AppointmentTestData.Start.AddHours(4), AppointmentTestData.Juan with { Name = "Maria Santos", Email = "maria@example.com" });

        (await store.AddBookedAsync(again, _cancellationToken)).Should().Be(HoldOutcome.Held);
        (await store.AddBookedAsync(newcomer, _cancellationToken)).Should().Be(HoldOutcome.Held);

        await using var system = await data.SystemAsync(_cancellationToken);
        var customers = await system.Customers.Where(customer => customer.ClientId == client.Id).OrderBy(customer => customer.Name).ToListAsync(_cancellationToken);
        customers.Select(customer => customer.Name).Should().Equal("Juan dela Cruz", "Maria Santos");
        customers[0].Mobile.Should().Be("0918 765 4321", "the newest mobile number is kept");
        (await store.FindAsync(again.Id, _cancellationToken))!.CustomerId.Should().Be(online.CustomerId);
        (await store.FindAsync(newcomer.Id, _cancellationToken))!.Should().BeEquivalentTo(new { Status = AppointmentStatus.Confirmed, CustomerId = customers[1].Id });
    }

    [Fact]
    public async Task A_booked_appointment_cannot_take_a_held_time()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        await AppointmentTestData.AddHoldAsync(data, client.Id, saved);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);

        var outcome = await data.ForClient<IAppointmentStore>(client.Id).AddBookedAsync(
            Book(saved, service, AppointmentTestData.Start.AddMinutes(30), AppointmentTestData.Juan with { Email = "maria@example.com" }), _cancellationToken);

        outcome.Should().Be(HoldOutcome.SlotTaken);
        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Customers.AnyAsync(customer => customer.ClientId == client.Id, _cancellationToken)).Should().BeFalse("nothing of the refused appointment is kept");
    }

    [Fact]
    public async Task Parallel_booked_appointments_for_one_new_customer_make_one_customer_record()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var bea = await DoubleBookingTests.AddStaffAsync(data, client.Id, saved.BranchId, "Bea");
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);

        var outcomes = await Task.WhenAll(
            data.ForClient<IAppointmentStore>(client.Id).AddBookedAsync(Book(saved, service, AppointmentTestData.Start), _cancellationToken),
            data.ForClient<IAppointmentStore>(client.Id).AddBookedAsync(Book(saved, service, AppointmentTestData.Start, staffId: bea), _cancellationToken));

        outcomes.Should().AllBeEquivalentTo(HoldOutcome.Held);
        await using var system = await data.SystemAsync(_cancellationToken);
        var customer = await system.Customers.SingleAsync(candidate => candidate.ClientId == client.Id, _cancellationToken);
        (await system.Appointments.Where(appointment => appointment.ClientId == client.Id).Select(appointment => appointment.CustomerId).ToListAsync(_cancellationToken))
            .Should().AllBeEquivalentTo(customer.Id);
    }

    [Fact]
    public async Task Moving_into_another_appointments_time_is_refused_and_changes_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (first, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var (second, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(2));
        var store = data.ForClient<IAppointmentStore>(client.Id);

        var overlapping = await store.ChangeTimeAsync(second.Id, saved.StaffId, appointment => appointment.MoveTo(saved.StaffId, first.StartUtc.AddMinutes(30), DateTimeOffset.UtcNow), _cancellationToken);
        var free = await store.ChangeTimeAsync(first.Id, saved.StaffId, appointment => appointment.MoveTo(saved.StaffId, first.StartUtc.AddMinutes(30), DateTimeOffset.UtcNow), _cancellationToken);

        overlapping.Error.Should().Be(IAppointmentStore.TimeTaken);
        (await store.FindAsync(second.Id, _cancellationToken))!.StartUtc.Should().Be(AppointmentTestData.Start.AddHours(2));
        free.Succeeded.Should().BeTrue("an appointment may move into its own old time");
        (await store.FindAsync(first.Id, _cancellationToken))!.StartUtc.Should().Be(AppointmentTestData.Start.AddMinutes(30));
    }

    [Fact]
    public async Task Parallel_moves_into_one_free_time_give_exactly_one_success()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var appointments = new List<Appointment>();
        for (var hour = 0; hour < 6; hour++)
        {
            appointments.Add((await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(hour * 2))).Appointment);
        }

        var target = AppointmentTestData.Start.AddHours(13);
        var results = await Task.WhenAll(appointments.Select(appointment =>
            data.ForClient<IAppointmentStore>(client.Id).ChangeTimeAsync(
                appointment.Id, saved.StaffId, changing => changing.MoveTo(saved.StaffId, target, DateTimeOffset.UtcNow), _cancellationToken)));

        results.Count(result => result.Succeeded).Should().Be(1);
        results.Where(result => !result.Succeeded).Should().AllSatisfy(result => result.Error.Should().Be(IAppointmentStore.TimeTaken));
        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Appointments.CountAsync(appointment => appointment.ClientId == client.Id && appointment.StartUtc == target, _cancellationToken)).Should().Be(1);
    }

    [Fact]
    public async Task Reassigning_races_with_a_new_hold_for_the_same_person_and_time()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var bea = await DoubleBookingTests.AddStaffAsync(data, client.Id, saved.BranchId, "Bea");
        var (appointment, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var service = await AppointmentTestData.ServiceAsync(data, saved.ServiceId);

        for (var round = 0; round < 3; round++)
        {
            var start = AppointmentTestData.Start.AddDays(round + 1);
            var reassign = data.ForClient<IAppointmentStore>(client.Id).ChangeTimeAsync(
                appointment.Id, bea, changing => changing.MoveTo(bea, start, DateTimeOffset.UtcNow), _cancellationToken);
            var hold = data.ForClient<IAppointmentStore>(client.Id).AddHoldAsync(
                AppointmentTestData.NewHold(saved, service, start, AppointmentTestData.Juan with { Email = $"maria{round}@example.com" }, staffId: bea), _cancellationToken);
            await Task.WhenAll(reassign, hold);

            ((await reassign).Succeeded ? 1 : 0).Should().Be(await hold == HoldOutcome.Held ? 0 : 1, "exactly one of them gets Bea at that time");
        }

        await using var system = await data.SystemAsync(_cancellationToken);
        var beasTimes = await system.Appointments
            .Where(row => row.StaffId == bea && (row.Status == AppointmentStatus.Confirmed || row.Status == AppointmentStatus.Unverified))
            .Select(row => row.StartUtc)
            .ToListAsync(_cancellationToken);
        beasTimes.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task A_failed_change_is_not_saved_and_cancelling_frees_the_time()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (appointment, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var store = data.ForClient<IAppointmentStore>(client.Id);

        var tooEarly = await store.UpdateAsync(appointment.Id, changing => changing.MarkCompleted(DateTimeOffset.UtcNow), _cancellationToken);
        var cancelled = await store.UpdateAsync(appointment.Id, changing => changing.Cancel(CancelledBy.Business, DateTimeOffset.UtcNow), _cancellationToken);

        tooEarly.Succeeded.Should().BeFalse();
        cancelled.Succeeded.Should().BeTrue();
        (await store.FindAsync(appointment.Id, _cancellationToken))!.Should().BeEquivalentTo(new { Status = AppointmentStatus.Cancelled, CancelledBy = (CancelledBy?)CancelledBy.Business });
        (await AppointmentTestData.AddHoldAsync(data, client.Id, saved, contact: AppointmentTestData.Juan with { Email = "maria@example.com" })).Status
            .Should().Be(AppointmentStatus.Unverified, "the cancelled appointment's time is free");
    }

    [Fact]
    public async Task Follow_up_notes_are_saved_on_appointments_and_inquiries()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var (appointment, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved);
        var store = data.ForClient<IAppointmentStore>(client.Id);
        var inquiry = Inquiry.ForMessage(saved.BranchId, "Maria", "maria@example.com", null, "Do you do weddings?", DateTimeOffset.UtcNow);
        await store.AddInquiryAsync(inquiry, _cancellationToken);
        var note = FollowUp.Create(true, FollowUpOutcome.Booked, "Booked for Friday", DataAccess.Now).Value!;

        await store.UpdateAsync(appointment.Id, changing => changing.Cancel(CancelledBy.Customer, DateTimeOffset.UtcNow), _cancellationToken);
        (await store.UpdateAsync(appointment.Id, changing => changing.RecordFollowUp(note, DateTimeOffset.UtcNow), _cancellationToken)).Succeeded.Should().BeTrue();
        (await store.UpdateInquiryAsync(inquiry.Id, changing =>
        {
            changing.RecordFollowUp(note);
            return Domain.Result.Success;
        }, _cancellationToken)).Succeeded.Should().BeTrue();

        (await store.FindAsync(appointment.Id, _cancellationToken))!.FollowUp.Should().Be(note);
        var inquiries = await data.ForClient<IAppointmentQueries>(client.Id).ListInquiriesAsync([saved.BranchId], DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(1), _cancellationToken);
        inquiries.Should().ContainSingle().Which.FollowUp.Should().Be(note);
    }

    private static Appointment Book(CatalogIsolationTests.SavedCatalog saved, Service service, DateTimeOffset start, ContactDetails? contact = null, Guid? staffId = null) =>
        Appointment.Book(saved.BranchId, staffId ?? saved.StaffId, service, start, contact ?? AppointmentTestData.Juan, Secrets.NewToken(), DateTimeOffset.UtcNow);
}
