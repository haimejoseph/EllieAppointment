using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>
/// "Any available" requests racing for the same time, through the real handler and database: each free person is
/// given to exactly one of them, and nobody is double-booked.
/// </summary>
public sealed class AnyAvailableRaceTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Parallel_any_available_requests_never_double_book_a_person()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var bea = await DoubleBookingTests.AddStaffAsync(data, client.Id, saved.BranchId, "Bea");
        var allDay = WeeklyHours.From(Enum.GetValues<DayOfWeek>().Select(day => new WeeklyRange(day, new TimeOfDayRange(0, TimeOfDayRange.MinutesPerDay))));
        (await data.ForClient<IScheduleStore>(client.Id).UpdateAsync(schedule => schedule.SetOpeningHours(saved.BranchId, allDay, DateTimeOffset.UtcNow), _cancellationToken))
            .Succeeded.Should().BeTrue();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(index => Handler(data, client.Id).HoldAsync(
            new AppointmentRequest(saved.BranchId, saved.ServiceId, null, AppointmentTestData.Start, "Customer", $"customer{index}@example.com", "0917 123 4567", null, true, null),
            _cancellationToken)));

        results.Count(result => result.Succeeded).Should().Be(2);
        results.Where(result => !result.Succeeded).Should().OnlyContain(result => result.Error == AppointmentRequestHandler.SlotTaken);
        var held = await Task.WhenAll(results.Where(result => result.Succeeded).Select(result =>
            data.ForClient<IAppointmentStore>(client.Id).FindAsync(result.Value!.AppointmentId, _cancellationToken)));
        held.Select(appointment => appointment!.StaffId).Should().BeEquivalentTo([saved.StaffId, bea]);
        held.Should().OnlyContain(appointment => appointment!.Status == AppointmentStatus.Unverified);
    }

    private static AppointmentRequestHandler Handler(DataAccess data, Guid clientId) =>
        new(
            new SlotFinder(
                data.ForClient<ICatalogStore>(clientId),
                data.ForClient<IScheduleStore>(clientId),
                data.ForClient<IAppointmentStore>(clientId),
                new FewestAppointmentsAssigner(Random.Shared),
                TimeProvider.System),
            data.ForClient<IAppointmentStore>(clientId),
            data.ForClient<ICatalogStore>(clientId),
            data.ForClient<IAlertRecipients>(clientId),
            data.Emails,
            new AppointmentSettings(),
            TimeProvider.System);
}
