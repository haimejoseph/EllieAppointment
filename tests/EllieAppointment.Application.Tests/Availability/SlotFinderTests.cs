using EllieAppointment.Application.Availability;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Availability;

/// <summary>
/// The slot search never trusts what was asked: only qualified, active staff of the branch count, and only for a
/// service that is bookable there.
/// </summary>
public sealed class SlotFinderTests : IAsyncLifetime
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly DateOnly _tuesday = ScheduleTestSetup.Today.AddDays(1);

    public async ValueTask InitializeAsync()
    {
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Makati.Id, ScheduleTestSetup.Weekdays(9, 17), _cancellationToken);
        await _setup.BranchHandler().SetOpeningHoursAsync(_setup.Cebu.Id, ScheduleTestSetup.Weekdays(13, 17), _cancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Any_available_considers_only_the_staff_who_perform_the_service_at_that_branch()
    {
        var slots = (await Find(_setup.Makati.Id, null)).Value!;

        slots.Should().HaveCount(15);
        slots.Should().OnlyContain(slot => slot.StaffIds.SequenceEqual(new[] { _setup.Ana.Id }), "Cara does not cut hair and Ben works in Cebu");
    }

    [Fact]
    public async Task Each_branch_uses_its_own_hours()
    {
        var cebu = (await Find(_setup.Cebu.Id, null)).Value!;

        cebu.Select(slot => slot.LocalStart.Hour).Should().Equal(13, 13, 14, 14, 15, 15, 16);
        cebu.Should().OnlyContain(slot => slot.StaffIds.SequenceEqual(new[] { _setup.Ben.Id }));
    }

    [Fact]
    public async Task A_chosen_staff_member_must_perform_the_service_at_that_branch()
    {
        (await Find(_setup.Makati.Id, _setup.Ana.Id)).Value.Should().HaveCount(15);
        (await Find(_setup.Makati.Id, _setup.Cara.Id)).Error.Should().Contain("does not perform this service");
        (await Find(_setup.Makati.Id, _setup.Ben.Id)).Error.Should().Contain("does not perform this service", "Ben works in Cebu");
        (await Find(_setup.Makati.Id, Guid.NewGuid())).Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task A_service_that_is_not_bookable_at_the_branch_has_no_slots()
    {
        (await Find(_setup.Cebu.Id, null, serviceId: _setup.Catalog.Services.Single(service => service.Name == "Hair color").Id)).Error.Should().Contain("not offered at this branch");
        (await Find(Guid.NewGuid(), null)).Error.Should().Contain("not offered at this branch");

        _setup.Catalog.BranchServices.RemoveAll(link => link.BranchId == _setup.Makati.Id && link.ServiceId == _setup.Haircut.Id);
        (await Find(_setup.Makati.Id, null)).Error.Should().Contain("not offered at this branch");
    }

    [Fact]
    public async Task Inactive_staff_are_never_offered()
    {
        await _setup.Catalog.UpdateAsync(catalog => catalog.DeactivateStaff(_setup.Ana.Id), _cancellationToken);

        (await Find(_setup.Makati.Id, null)).Error.Should().Contain("not offered at this branch", "nobody else at Makati cuts hair");
        (await Find(_setup.Makati.Id, _setup.Ana.Id)).Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task The_branchs_rules_and_the_staff_members_time_off_apply()
    {
        await _setup.BranchHandler().SetRulesAsync(_setup.Makati.Id, AppointmentRules.Default with { SlotIntervalMinutes = 60 }, _cancellationToken);
        await _setup.StaffHandler().AddTimeOffAsync(_setup.Ana.Id, new TimeBlockInput(ScheduleTestSetup.Local(_tuesday, 9), ScheduleTestSetup.Local(_tuesday, 12), null), _cancellationToken);

        var slots = (await Find(_setup.Makati.Id, null)).Value!;

        slots.Select(slot => slot.LocalStart.Hour).Should().Equal(12, 13, 14, 15, 16);
    }

    [Fact]
    public async Task A_branch_offers_its_bookable_services_with_the_staff_who_perform_them()
    {
        var makati = await _setup.Slots().OfferedAtAsync(_setup.Makati.Id, _cancellationToken);
        var cebu = await _setup.Slots().OfferedAtAsync(_setup.Cebu.Id, _cancellationToken);

        makati.Select(service => service.Name).Should().Equal("Hair color", "Haircut");
        makati.Single(service => service.Name == "Haircut").Staff.Should().Equal(new StaffChoice(_setup.Ana.Id, "Ana"));
        makati.Single(service => service.Name == "Hair color").Staff.Should().Equal(new StaffChoice(_setup.Cara.Id, "Cara"));
        cebu.Should().ContainSingle().Which.Should().Match<OfferedService>(service => service.Name == "Haircut" && service.DurationMinutes == 60 && service.Staff.Single().Name == "Ben");
    }

    [Fact]
    public async Task A_search_covers_a_limited_range_of_dates()
    {
        (await _setup.Slots().FindAsync(new SlotQuery(_setup.Makati.Id, _setup.Haircut.Id, null, _tuesday, _tuesday.AddDays(-1)), _cancellationToken))
            .Error.Should().Contain("last date cannot be before the first");
        (await _setup.Slots().FindAsync(new SlotQuery(_setup.Makati.Id, _setup.Haircut.Id, null, _tuesday, _tuesday.AddDays(SlotFinder.MaxDays)), _cancellationToken))
            .Error.Should().Contain($"at most {SlotFinder.MaxDays} days");
        (await _setup.Slots().FindAsync(new SlotQuery(_setup.Makati.Id, _setup.Haircut.Id, null, _tuesday, _tuesday.AddDays(SlotFinder.MaxDays - 1)), _cancellationToken))
            .Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Existing_appointments_and_their_buffers_are_busy_time()
    {
        _setup.Haircut.SetBuffers(0, 30);
        var start = LocalTimes.ToUtc(LocalTimes.Zone("Asia/Manila"), _tuesday, 10 * 60);
        var contact = new Domain.Appointments.ContactDetails("Juan", "juan@example.com", "09171234567", null);
        await _setup.Appointments.AddHoldAsync(
            Domain.Appointments.Appointment.Hold(_setup.Makati.Id, _setup.Ana.Id, _setup.Haircut, start, contact, "123456", TimeSpan.FromMinutes(10), ScheduleTestSetup.Now),
            _cancellationToken);

        var slots = (await Find(_setup.Makati.Id, _setup.Ana.Id)).Value!;

        // 10:00-11:30 is taken; an hour plus 30 minutes of cleanup must also fit before it.
        slots.Select(slot => slot.LocalStart.TimeOfDay.TotalHours).Should().NotContain([8.5, 9, 9.5, 10, 10.5, 11]).And.Contain([11.5, 15.5]);
    }

    private Task<Domain.Result<IReadOnlyList<AvailableSlot>>> Find(Guid branchId, Guid? staffId, Guid? serviceId = null) =>
        _setup.Slots().FindAsync(new SlotQuery(branchId, serviceId ?? _setup.Haircut.Id, staffId, _tuesday, _tuesday), _cancellationToken);
}
